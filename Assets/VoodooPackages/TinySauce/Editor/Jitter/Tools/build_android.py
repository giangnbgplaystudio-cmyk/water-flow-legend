#!/usr/bin/env python3
"""Build Android or export iOS with a per-build SDK assembly name in an isolated project."""
import _thread
import argparse
import base64
import contextlib
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import signal
import stat
import subprocess
import sys
import tempfile
import threading
import time
import uuid
import xml.etree.ElementTree as ET
import importlib.util

SDK_ASMDEF = Path('Assets/VoodooPackages/TinySauce/TinySauce.asmdef')
PRELOAD_SCENE = 'Assets/VoodooPackages/TinySauce/Preload/Scene/TSPreloadScene.unity'


def read_json(path):
    """Unity accepts a UTF-8 BOM in .asmdef/.asmref/package.json files; json.loads does not."""
    return json.loads(Path(path).read_text(encoding='utf-8-sig'))


def write_json(path, data):
    """Write UTF-8 without a BOM, which Unity accepts."""
    Path(path).write_text(json.dumps(data, indent=2) + '\n', encoding='utf-8')


def assembly_alias(seed):
    digest = hashlib.sha256(('assembly:TinySauce|' + seed).encode()).digest()
    return 'A' + base64.b32encode(digest).decode().lower()[:12]


def jitter_preload_scene(stage, alias):
    """Move only the staged scene, preserving its GUID and build-list position."""
    source = stage / PRELOAD_SCENE
    if not source.exists():
        return {}
    token = 'S' + hashlib.sha256(('preload:' + alias).encode()).hexdigest()[:16]
    destination = 'Assets/' + token + '.unity'
    target = stage / destination
    if target.exists() or Path(str(target) + '.meta').exists():
        raise ValueError('Generated preload scene path already exists')
    meta = Path(str(source) + '.meta')
    if not meta.is_file():
        raise ValueError('Preload scene GUID metadata is missing')
    source.rename(target)
    meta.rename(Path(str(target) + '.meta'))
    for root in (stage / 'Assets', stage / 'Packages', stage / 'ProjectSettings'):
        for path in root.rglob('*'):
            if not path.is_file() or path.suffix not in ('.cs', '.asset', '.prefab', '.unity', '.json'):
                continue
            raw = path.read_bytes()
            if b'TSPreloadScene' not in raw:
                continue
            try:
                text = raw.decode('utf-8')
            except UnicodeDecodeError:
                raise ValueError('Binary preload reference requires text serialization: ' + str(path))
            updated = text.replace(PRELOAD_SCENE, destination)
            updated = updated.replace(PRELOAD_SCENE[:-6], destination[:-6])
            # Exact short-name string literals used by SceneManager callers.
            updated = updated.replace('"TSPreloadScene"', '"' + token + '"')
            if updated != text:
                path.write_bytes(updated.encode('utf-8'))
    return {PRELOAD_SCENE: destination}


def stage_project(source, stage, alias):
    """Only mutate the newly created staging copy; asset GUIDs stay unchanged."""
    if not re.fullmatch(r'A[a-z2-7]{12}', alias):
        raise ValueError('Invalid generated assembly name')
    source, stage = Path(source).resolve(), Path(stage).resolve()
    if source == stage or source in stage.parents or stage in source.parents:
        raise ValueError('Staging must be outside the source project')
    if not (source / SDK_ASMDEF).is_file():
        raise ValueError('TinySauce.asmdef was not found in the source project')
    if read_json(source / SDK_ASMDEF)['name'] != 'TinySauce':
        raise ValueError('Expected the source runtime assembly to be named TinySauce')
    stage.mkdir(exist_ok=False)
    for fraction, folder in ((0.02, 'Assets'), (0.08, 'Packages'), (0.09, 'ProjectSettings')):
        progress(fraction, 'Copying ' + folder + ' to the staging project')
        shutil.copytree(source / folder, stage / folder)
    cache = source / 'Library/PackageCache'
    if cache.is_dir():
        progress(0.10, 'Copying the package cache to the staging project')
        shutil.copytree(cache, stage / 'Library/PackageCache')
    # Resolve local package paths against the original project's Packages folder.
    source_packages = source / 'Packages'
    staged_packages = stage / 'Packages'
    manifest_path = staged_packages / 'manifest.json'
    manifest = read_json(manifest_path)
    for package, version in manifest.get('dependencies', {}).items():
        if not version.startswith('file:'):
            continue
        original = source_packages / version[5:]
        if original.is_dir():
            destination = staged_packages / package
            if not destination.exists():
                shutil.copytree(original.resolve(), destination)
            manifest['dependencies'][package] = 'file:' + package
        elif original.suffix.lower() == '.tgz' and original.is_file():
            resolved = original.resolve()
            if source_packages in resolved.parents and resolved.suffix.lower() == '.tgz':
                # The initial Packages copy already includes this archive.
                reference = resolved.relative_to(source_packages)
            else:
                # Separate directories keep archives with the same filename distinct.
                archive_dir = Path(tempfile.mkdtemp(prefix='local-package-', dir=stage))
                destination = archive_dir / original.name
                shutil.copy2(original, destination)
                reference = Path('..') / destination.relative_to(stage)
            manifest['dependencies'][package] = 'file:' + reference.as_posix()
        else:
            raise ValueError(f'Local package {package} must be an existing directory or .tgz file: {original}')
    write_json(manifest_path, manifest)
    # Packages in Library are normally immutable and can be replaced by UPM.
    # Embed SDK consumers in the staged project so their rewritten references persist.
    staged_cache = stage / 'Library/PackageCache'
    embedded_consumers = set()
    for package in sorted(staged_cache.iterdir()) if staged_cache.is_dir() else ():
        descriptor = package / 'package.json'
        if not descriptor.is_file():
            continue
        candidates = (path for path in package.rglob('*') if path.is_file() and
                      (path.suffix.lower() in ('.asmdef', '.asmref', '.asset', '.prefab', '.unity', '.dll')
                       or path.name == 'link.xml'))
        if not any(b'TinySauce' in path.read_bytes() for path in candidates):
            continue
        name = read_json(descriptor)['name']
        if not re.fullmatch(r'[a-z0-9][a-z0-9._-]*', name):
            raise ValueError('Invalid cached package name: ' + name)
        destination = stage / 'Packages' / name
        if name in embedded_consumers:
            raise ValueError('Multiple cached versions of SDK consumer; embed the active package first: ' + name)
        if destination.exists():
            # An embedded/local package takes precedence over registry cache entries.
            continue
        shutil.copytree(package, destination)
        embedded_consumers.add(name)
    runtime = stage / SDK_ASMDEF
    data = read_json(runtime)
    data['name'] = alias
    write_json(runtime, data)
    for root in (stage / 'Assets', stage / 'Packages'):
        for path in root.rglob('*'):
            if not path.is_file():
                continue
            if path.suffix in ('.asmdef', '.asmref'):
                data = read_json(path)
                if 'references' in data:
                    data['references'] = [alias if value == 'TinySauce' else value for value in data['references']]
                if data.get('reference') == 'TinySauce':
                    data['reference'] = alias
                write_json(path, data)
            elif path.name == 'link.xml':
                tree = ET.parse(path)
                changed = False
                for assembly in tree.iter('assembly'):
                    if assembly.get('fullname') in ('TinySauce', 'TinySauce.dll'):
                        old = assembly.get('fullname')
                        assembly.set('fullname', alias + ('.dll' if old.endswith('.dll') else ''))
                        changed = True
                if changed:
                    tree.write(path, encoding='utf-8', xml_declaration=True)
            elif path.suffix in ('.asset', '.prefab', '.unity'):
                raw = path.read_bytes()
                if not raw.startswith((b'%YAML', b'\xef\xbb\xbf%YAML')):
                    if b'TinySauce.dll' in raw or b'\x09\x00\x00\x00TinySauce' in raw:
                        raise ValueError('Binary asset has an SDK assembly reference; use Force Text serialization: ' + str(path.relative_to(stage)))
                    continue
                original = text = raw.decode('utf-8')
                text = re.sub(r'(?m)(m_EditorClassIdentifier:\s*)TinySauce(?=::)', lambda m: m[1] + alias, text)
                text = re.sub(r'(\btype:\s*\{[^}\n]*\basm:\s*)TinySauce(?=\s*[,}])', lambda m: m[1] + alias, text)
                text = re.sub(r'''(?m)^(\s*(?:m_TargetAssemblyTypeName|m_ObjectArgumentAssemblyTypeName):[^\r\n]*?,\s*)TinySauce(?=[,\s"']|$)''',
                              lambda m: m[1] + alias, text)
                text = re.sub(r'''(?m)^(\s*m_AssemblyName:\s*["']?)TinySauce(?=(?:\.dll)?["']?\s*$)''',
                              lambda m: m[1] + alias, text)
                if text != original:
                    # Preserve the UTF-8 BOM and line endings, including CRLF on Windows.
                    path.write_bytes(text.encode('utf-8'))
            elif path.suffix == '.dll':
                raw = path.read_bytes()
                if b'TinySauce\0' in raw or b'TinySauce.dll' in raw:
                    raise ValueError('Precompiled DLL may reference TinySauce; rebuild that consumer from source for the staged assembly: ' + str(path.relative_to(stage)))
    helper_spec = importlib.util.spec_from_file_location('stage_identifiers', Path(__file__).with_name('stage_identifiers.py'))
    helper = importlib.util.module_from_spec(helper_spec)
    helper_spec.loader.exec_module(helper)
    progress(0.13, 'Renaming SDK identifiers in the staging project')
    helper.prepare(stage, alias)
    scene_paths = jitter_preload_scene(stage, alias)
    write_json(stage / 'jitter-build.json', {'assembly': alias, 'scenePaths': scene_paths})
    return scene_paths


# --- Staging lifecycle, cancellation and progress -----------------------------
#
# Lines starting with '##jitter:' are read by TinySauceJitterBuildRunner.cs:
#   ##jitter:progress <0..1> <phase>   overall progress
#   ##jitter:unity <line>              one line of the isolated Unity Editor log
#   ##jitter:workdir <path>            the staging folder (for last-resort cleanup after a hard kill)
#   ##jitter:log <path>                where the full Unity build log was saved
# Any other line is ordinary output. Exit codes: 0 success, 130 cancelled, anything else failure.

STAGING_PREFIX = 'tinysauce-assembly-jitter-'
OWNER_FILE = 'owner.pid'
KEEP_FILE = 'KEEP'  # --keep-stage and --stage-only copies belong to the user; the sweep never deletes them.
# Copies with no verifiable owner (older TinySauce versions, Windows) are deleted after this long.
UNOWNED_STAGING_MAX_AGE = 6 * 3600
# A live owner PID may have been reused by an unrelated process. No build runs this long.
OWNED_STAGING_MAX_AGE = 24 * 3600
CANCELLED_EXIT_CODE = 130
UNITY_TERMINATE_GRACE = 15
SAVED_LOG = Path('Logs') / 'TinySauceJitterBuild.log'


class _SafeStream:
    """Line-atomic output that keeps running (and cleaning up) when the reader has gone away.

    Each thread's text is written one whole line at a time, so lines forwarded from child
    processes never split a ##jitter: line. A broken pipe (usually the Editor quitting)
    silences output instead of raising in the middle of cleanup."""
    _lock = threading.RLock()  # Re-entrant: the signal handler may print while the main thread is writing.

    def __init__(self, stream):
        self._stream = stream
        self._broken = False
        self._local = threading.local()

    def write(self, text):
        complete, newline, rest = (getattr(self._local, 'pending', '') + text).rpartition('\n')
        self._local.pending = rest
        if newline:
            self._emit(complete + newline)
        return len(text)

    def flush(self):
        pending = getattr(self._local, 'pending', '')
        self._local.pending = ''
        self._emit(pending)

    def _emit(self, text):
        if self._broken:
            return
        with self._lock:
            try:
                if text:
                    self._stream.write(text)
                self._stream.flush()
            except (BrokenPipeError, OSError, ValueError):
                self._broken = True

    def __getattr__(self, name):
        return getattr(self._stream, name)


def _forward_output(process):
    """Relay a child's output through our own stdout.

    Children never get the Editor's pipe, so if this process is killed the Editor sees the
    end of its output at once instead of waiting for orphaned children to exit."""
    def loop():
        with process.stdout:
            for raw in iter(process.stdout.readline, b''):
                sys.stdout.write(raw.decode('utf-8', 'replace').rstrip('\r\n') + '\n')
        sys.stdout.flush()
    thread = threading.Thread(target=loop, name='jitter-forward-output', daemon=True)
    thread.start()
    return thread


def progress(fraction, message):
    print('##jitter:progress %.3f %s' % (fraction, message), flush=True)


class _Interrupts:
    """Turn the first SIGINT/SIGTERM/SIGHUP/SIGBREAK or cancel request into KeyboardInterrupt.

    Later signals, and any signal while cleanup runs, are ignored, so a second
    Ctrl-C cannot leave a half-deleted staging copy behind."""
    armed = True
    fired = False

    @classmethod
    def handler(cls, signum, frame):
        if cls.fired:
            print('Cancellation already in progress; still cleaning up.', flush=True)
            return
        if not cls.armed:
            print('Ignoring the cancel request: the build is already finishing.', flush=True)
            return
        cls.fired = True
        raise KeyboardInterrupt

    @classmethod
    def install(cls):
        for name in ('SIGINT', 'SIGTERM', 'SIGHUP', 'SIGBREAK'):
            if hasattr(signal, name):
                signal.signal(getattr(signal, name), cls.handler)

    @classmethod
    def watch(cls, cancel_file):
        """Cancel the build when the Editor creates the cancel file, or when the Editor dies (POSIX)."""
        parent = os.getppid()

        def loop():
            while not cls.fired:
                orphaned = os.name != 'nt' and os.getppid() != parent
                if orphaned or (cancel_file and cancel_file.exists()):
                    print('Parent process exited; cancelling.' if orphaned else 'Cancel requested.', flush=True)
                    # Runs the SIGINT handler above in the main thread. Every wait in the
                    # main thread polls, so this is seen within a fraction of a second.
                    _thread.interrupt_main()
                    return
                time.sleep(0.25)
        threading.Thread(target=loop, name='jitter-cancel-watch', daemon=True).start()


def _owner_alive(pid):
    if os.name == 'nt':
        return None  # os.kill(pid, 0) terminates the process on Windows.
    try:
        os.kill(pid, 0)
    except ProcessLookupError:
        return False
    except PermissionError:
        return True
    except OSError:
        return None
    return True


def _remove_tree(path):
    def make_writable(function, target, *_):
        os.chmod(target, stat.S_IWRITE | stat.S_IREAD | stat.S_IEXEC)
        function(target)
    if sys.version_info >= (3, 12):
        shutil.rmtree(path, onexc=make_writable)
    else:
        shutil.rmtree(path, onerror=make_writable)


def sweep_stale_staging():
    """Delete staging copies leaked by crashed or killed runs."""
    for candidate in Path(tempfile.gettempdir()).glob(STAGING_PREFIX + '*'):
        try:
            if not candidate.is_dir() or candidate.is_symlink() or (candidate / KEEP_FILE).exists():
                continue
            try:
                alive = _owner_alive(int((candidate / OWNER_FILE).read_text().strip()))
            except (OSError, ValueError):
                alive = None
            age = time.time() - candidate.stat().st_mtime
            if alive is False or (alive is None and age > UNOWNED_STAGING_MAX_AGE) or age > OWNED_STAGING_MAX_AGE:
                print('Removing a staging copy left by an earlier build:', candidate, flush=True)
                _remove_tree(candidate)
        except OSError as error:
            print('Could not remove the old staging copy %s: %s' % (candidate, error), flush=True)


@contextlib.contextmanager
def staging_directory(keep):
    """Own the multi-gigabyte staging copy for exactly the lifetime of the build.

    tempfile.TemporaryDirectory also registers a finalizer, so the copy is
    removed on interpreter exit even if this context is never unwound."""
    if keep:
        work = Path(tempfile.mkdtemp(prefix=STAGING_PREFIX))
        (work / KEEP_FILE).write_text('Kept by build_android.py --keep-stage or --stage-only. Delete this folder when done.\n')
        print('##jitter:workdir', work, flush=True)
        try:
            yield work
        finally:
            print('Kept the staging folder (delete it yourself):', work, flush=True)
        return
    temporary = tempfile.TemporaryDirectory(prefix=STAGING_PREFIX)
    work = Path(temporary.name)
    (work / OWNER_FILE).write_text(str(os.getpid()))
    print('##jitter:workdir', work, flush=True)
    try:
        yield work
    finally:
        _Interrupts.armed = False
        progress(0.98, 'Removing the staging copy')
        try:
            temporary.cleanup()
        except OSError as error:
            # Leave it to the next build's sweep rather than hide the build result.
            print('Could not fully remove %s (%s); the next build will retry.' % (work, error), flush=True)


def run_child(command, env=None, check=True):
    """Run a helper process, polling so a cancel request is seen at once, and stop it if cancelled."""
    process = subprocess.Popen(command, env=env, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
    forward = _forward_output(process)
    try:
        while process.poll() is None:
            time.sleep(0.1)
        forward.join(5)
    finally:
        if process.poll() is None:
            process.terminate()
            try:
                process.wait(10)
            except subprocess.TimeoutExpired:
                process.kill()
                process.wait()
    if check and process.returncode:
        raise subprocess.CalledProcessError(process.returncode, command)
    return process.returncode


def prepare_asset_tools(work, env):
    packages = work / 'asset-tools'
    install = ['install', '--disable-pip-version-check']
    if os.name == 'nt':
        # Older Windows venv launchers can fail to start a Python installed in a path with spaces.
        # Run the base interpreter directly and keep the dependencies in this build's work directory.
        python = sys.executable
        ensurepip = importlib.util.find_spec('ensurepip')
        bundled_pip = None
        if ensurepip and ensurepip.origin:
            wheels = Path(ensurepip.origin).with_name('_bundled')
            bundled_pip = next(wheels.glob('pip-*.whl'), None)
        # Standard CPython includes a pip wheel even when pip was not installed with Python.
        if bundled_pip:
            run_pip = ('import runpy, sys\n'
                       'sys.path.insert(0, sys.argv.pop(1))\n'
                       'runpy.run_module("pip", run_name="__main__")')
            pip = [python, '-I', '-S', '-c', run_pip, str(bundled_pip)]
        else:
            pip = [python, '-I', '-m', 'pip']
        install += ['--ignore-installed', '--target', str(packages)]
        env['TINYSAUCE_JITTER_PYTHON_PACKAGES'] = str(packages)
    else:
        run_child([sys.executable, '-m', 'venv', str(packages)])
        python = str(packages / 'bin/python')
        pip = [python, '-m', 'pip']
        env.pop('TINYSAUCE_JITTER_PYTHON_PACKAGES', None)
    run_child(pip + install + ['--quiet', 'UnityPy==1.25.4'])
    env['TINYSAUCE_JITTER_PYTHON'] = python


def _terminate_tree(process, work):
    """Stop the Unity CLI and the Editor it launched, then any process still using this staging folder."""
    if process.poll() is None:
        print('Stopping the isolated Unity build...', flush=True)
        try:
            if os.name == 'nt':
                subprocess.run(['taskkill', '/T', '/F', '/PID', str(process.pid)],
                               stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
            else:
                os.killpg(process.pid, signal.SIGTERM)
                try:
                    process.wait(UNITY_TERMINATE_GRACE)
                except subprocess.TimeoutExpired:
                    os.killpg(process.pid, signal.SIGKILL)
        except (ProcessLookupError, PermissionError):
            pass
        try:
            process.wait(30)
        except subprocess.TimeoutExpired:
            process.kill()
    if os.name != 'nt':
        # Fallback in case the CLI detached the Editor from its process group. The folder
        # name is unique to this run, and matching the name rather than the full path also
        # catches the /private/var form of macOS temp paths.
        try:
            listing = subprocess.run(['ps', '-axo', 'pid=,command='], capture_output=True, text=True).stdout
        except OSError:
            return
        for row in listing.splitlines():
            pid, _, command = row.strip().partition(' ')
            if work.name in command and pid.isdigit() and int(pid) != os.getpid():
                print('Stopping a leftover process from this build:', pid, flush=True)
                try:
                    os.kill(int(pid), signal.SIGKILL)
                except (ProcessLookupError, PermissionError):
                    pass


def run_unity(command, env, log_path, work, start, end):
    """Run the isolated build, streaming its Editor log and turning Unity's progress lines into progress."""
    detach = {'creationflags': subprocess.CREATE_NEW_PROCESS_GROUP} if os.name == 'nt' else {'start_new_session': True}
    process = subprocess.Popen(command, env=env, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, **detach)
    _forward_output(process)
    fraction, position, partial = start, 0, b''

    def drain():
        nonlocal fraction, position, partial
        try:
            if log_path.stat().st_size < position:  # The log was recreated.
                position, partial = 0, b''
            with open(log_path, 'rb') as log:
                log.seek(position)
                chunk = log.read()
                position = log.tell()
        except OSError:
            return
        *lines, partial = (partial + chunk).split(b'\n')
        for raw in lines:
            line = raw.decode('utf-8', 'replace').rstrip('\r')
            print('##jitter:unity', line, flush=True)
            if line.startswith('DisplayProgressbar: '):
                # Unity reports phases, not percentages: move part of the way toward the end of the band.
                fraction += (end - fraction) * 0.015
                progress(fraction, 'Unity: ' + line[len('DisplayProgressbar: '):].strip())

    try:
        while True:
            code = process.poll()
            drain()
            if code is not None:
                return code
            time.sleep(0.25)
    finally:
        _terminate_tree(process, work)
        drain()
        if partial:  # The last line may have no newline.
            print('##jitter:unity', partial.decode('utf-8', 'replace').rstrip('\r'), flush=True)


def find_unity_cli():
    cli = shutil.which('unity')
    if not cli:
        installed = Path.home() / '.unity/bin' / ('unity.exe' if os.name == 'nt' else 'unity')
        if installed.is_file():
            cli = str(installed)
    if not cli:
        raise RuntimeError('Unity CLI is required to launch the isolated build')
    return cli


def save_log(log_path, source):
    if not log_path.is_file():
        return
    saved = source / SAVED_LOG
    try:
        saved.parent.mkdir(exist_ok=True)
        shutil.copyfile(log_path, saved)
        print('##jitter:log', saved, flush=True)
    except OSError as error:
        print('Could not save the Unity build log:', error, flush=True)


def build(args, source, output, ios, export_project, app_bundle):
    seed = args.seed or uuid.uuid4().hex
    alias = assembly_alias(seed)
    progress(0.0, 'Checking for old staging copies')
    sweep_stale_staging()
    with staging_directory(args.keep_stage or args.stage_only) as work:
        stage = work / 'Project'
        log_path = work / 'build.log'
        try:
            scene_paths = stage_project(source, stage, alias)
            request_path = None
            allow_incomplete_settings = False
            if args.build_request:
                request = read_json(args.build_request)
                scenes = request.get('scenes')
                if not isinstance(scenes, list) or not scenes:
                    raise ValueError('Build request must contain selected scenes')
                scenes = [scene_paths.get(scene, scene) for scene in scenes]
                request['scenes'] = scenes
                for scene in scenes:
                    relative = Path(scene)
                    if relative.is_absolute() or '..' in relative.parts or not (stage / relative).is_file():
                        raise ValueError('Build scene is missing from the staging copy: ' + str(scene))
                allow_incomplete_settings = request.get('allowIncompleteSettings') is True
                request_path = work / 'build-request.json'
                request_path.write_text(json.dumps(request), encoding='utf-8')
            print('Prepared isolated project:', stage, flush=True)
            print('Player assembly:', alias + '.dll', flush=True)
            if args.stage_only:
                return 0
            cli = find_unity_cli()
            # Use a pinned parser in a private environment; never alter the user's Python.
            progress(0.16, 'Preparing asset tools')
            env = os.environ.copy()
            prepare_asset_tools(work, env)
            version = re.search(r'^m_EditorVersion: (.+)$',
                                (source / 'ProjectSettings/ProjectVersion.txt').read_text(encoding='utf-8-sig'), re.M)[1]
            env.update(TINYSAUCE_JITTER_SEED=seed, TINYSAUCE_JITTER_ASSEMBLY=alias,
                       TINYSAUCE_JITTER_OUTPUT=str(output), TINYSAUCE_JITTER_DEVELOPMENT='1' if args.development else '0',
                       TINYSAUCE_JITTER_APP_BUNDLE='1' if app_bundle else '0',
                       TINYSAUCE_JITTER_EXPORT_PROJECT='1' if export_project else '0')
            env['TINYSAUCE_JITTER_ASSET_MAP'] = str(work / 'serialized-types.json')
            env.pop('TINYSAUCE_JITTER_BUILD_REQUEST', None)
            env.pop('TINYSAUCE_JITTER_ALLOW_INCOMPLETE_SETTINGS', None)
            if allow_incomplete_settings:
                env['TINYSAUCE_JITTER_ALLOW_INCOMPLETE_SETTINGS'] = '1'
            if request_path:
                env['TINYSAUCE_JITTER_BUILD_REQUEST'] = str(request_path)
            # An explicitly requested jitter build must not inherit a diagnostic disable switch.
            env.pop('TINYSAUCE_JITTER_DISABLE', None)
            signing_variables = ('TINYSAUCE_JITTER_KEYSTORE', 'TINYSAUCE_JITTER_KEY_ALIAS',
                                 'TINYSAUCE_JITTER_KEYSTORE_PASSWORD', 'TINYSAUCE_JITTER_KEY_ALIAS_PASSWORD')
            if export_project:
                for key in signing_variables:
                    env.pop(key, None)
            output.parent.mkdir(parents=True, exist_ok=True)
            target = 'iOS' if ios else 'Android'
            method = 'BuildIos' if ios else 'BuildAndroid'
            progress(0.20, 'Building in the isolated Unity project')
            code = run_unity([cli, 'run', str(stage), '--editor-version', version,
                              '--timeout', '1800', '--log-file', str(log_path), '--no-tail',
                              '--', '-buildTarget', target, '-executeMethod',
                              'Voodoo.Runtime.Jitter.TinySauceJitterBuild.' + method],
                             env, log_path, work, 0.20, 0.90)
            if code:
                return code
            if ios:
                if not (output / 'Unity-iPhone.xcodeproj' / 'project.pbxproj').is_file():
                    raise RuntimeError('Unity did not produce an Xcode project: ' + str(output))
                return 0
            if not (output.is_dir() if export_project else output.is_file()):
                raise RuntimeError('Unity returned success without producing the requested output: ' + str(output))
            # The audit needs no signing credentials. Do not propagate them further.
            for key in signing_variables:
                env.pop(key, None)
            progress(0.92, 'Auditing the build output')
            audit = Path(__file__).resolve().with_name('audit_apk.py')
            python = [env['TINYSAUCE_JITTER_PYTHON']]
            if 'TINYSAUCE_JITTER_PYTHON_PACKAGES' in env:
                python += ['-I', '-S']
            return run_child(python + [str(audit), str(output), '--require-assembly-jitter',
                                       '--require-asset-jitter', '--require-identifier-jitter',
                                       '--expected-assembly', alias], env=env, check=False)
        finally:
            # The staging copy, and the log inside it, is about to be deleted.
            save_log(log_path, source)


def main():
    # Keep __pycache__ folders (which Unity would import as assets) out of the Tools folder,
    # for this script's imports and for the audit it runs.
    sys.dont_write_bytecode = True
    os.environ['PYTHONDONTWRITEBYTECODE'] = '1'
    sys.stdout = _SafeStream(sys.stdout)
    sys.stderr = _SafeStream(sys.stderr)
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--project', type=Path, default=Path(__file__).resolve().parents[6])
    parser.add_argument('--target', choices=('android', 'ios'), default='android')
    parser.add_argument('--output', type=Path, required=True, help='New package path or a new or empty export folder')
    parser.add_argument('--app-bundle', action='store_true', help='Build or export for App Bundle (implied by .aab output)')
    parser.add_argument('--export-project', action='store_true', help='Export a stand-alone Gradle project')
    parser.add_argument('--seed', default=os.environ.get('TINYSAUCE_JITTER_SEED'))
    parser.add_argument('--stage-only', action='store_true', help='Prepare the isolated project without launching Unity (implies --keep-stage)')
    parser.add_argument('--keep-stage', action='store_true', help='Keep the staging folder after the build, for debugging')
    parser.add_argument('--cancel-file', type=Path, help='Cancel the build, clean up and exit 130 when this file appears')
    parser.add_argument('--development', action='store_true')
    parser.add_argument('--build-request', type=Path, help='Build window scenes and options JSON')
    args = parser.parse_args()
    output = args.output.resolve()
    ios = args.target == 'ios'
    if ios and args.app_bundle:
        parser.error('--app-bundle is only supported on Android')
    export_project = ios or args.export_project
    app_bundle = args.app_bundle or (not export_project and output.suffix.lower() == '.aab')
    if export_project:
        if output.exists() and (not output.is_dir() or any(output.iterdir())):
            parser.error('--output must be a new or empty export folder')
    else:
        extension = '.aab' if app_bundle else '.apk'
        if output.suffix.lower() != extension or output.exists():
            parser.error('--output must be a new ' + extension + ' path')
    _Interrupts.install()
    _Interrupts.watch(args.cancel_file)
    try:
        code = build(args, args.project.resolve(), output, ios, export_project, app_bundle)
    except KeyboardInterrupt:
        print('Jitter build cancelled; the staging copy was removed.', flush=True)
        return CANCELLED_EXIT_CODE
    if code == 0:
        progress(1.0, 'Done')
    return code


if __name__ == '__main__':
    raise SystemExit(main())
