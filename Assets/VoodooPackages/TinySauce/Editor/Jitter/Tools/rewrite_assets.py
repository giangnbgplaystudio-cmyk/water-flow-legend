#!/usr/bin/env python3
"""Rewrite built Unity script identities in generated Android and iOS projects (UnityPy 1.25.4)."""
import argparse
import json
import os
from pathlib import Path
import re
import struct
import sys

if packages := os.environ.get('TINYSAUCE_JITTER_PYTHON_PACKAGES'):
    sys.path.insert(0, packages)
import UnityPy

ROOTS = ('Voodoo.Tiny.Sauce', 'Voodoo.Sauce', 'Voodoo.Analytics', 'VoodooPackages.TinySauce')
SERIALIZED_FILE = re.compile(r'(?:data\.unity3d|[^/]+\.assets|globalgamemanagers|level\d+)(?:\.split(\d+))?$')


def serialized_file_groups(names):
    """Return one group per Unity serialized file, joining split assets by index."""
    groups = {}
    for name in names:
        match = SERIALIZED_FILE.fullmatch(name.rsplit('/', 1)[-1])
        if match is None:
            continue
        part = match[1]
        base = name.rsplit('.split', 1)[0] if part is not None else name
        groups.setdefault(base, []).append((int(part) if part is not None else -1, name))
    for base, entries in sorted(groups.items()):
        entries.sort()
        indices = [index for index, _ in entries]
        if indices != [-1] and indices != list(range(len(entries))):
            raise ValueError('Invalid serialized asset parts: ' + base)
        yield base, [name for _, name in entries]


def owned(name):
    return name in ('TinySauce', 'TSSceneLoader') or name.startswith('TSSceneLoader+') or any(name == p or name.startswith(p + '.') for p in ROOTS)


def rewrite_references(raw, mapping, endian):
    """Replace complete aligned Unity strings only; keep padding and PPtrs intact.

    MonoBehaviour type trees can be stripped. UnityEvents still store aligned,
    length-prefixed assembly-qualified names, so these can be rewritten without
    interpreting or reserializing the rest of the component payload.
    """
    edits = []
    for match in re.finditer(rb'(?:Voodoo\.|VoodooPackages\.|TinySauce,|TSSceneLoader(?=[+,]))', raw):
        start = match.start() - 4
        if start < 0 or start % 4:
            continue
        size = struct.unpack_from(endian + 'I', raw, start)[0]
        end = start + 4 + size
        padded = (end + 3) & ~3
        if size > 4096 or padded > len(raw):
            continue
        try:
            value = raw[start + 4:end].decode('utf-8')
        except UnicodeDecodeError:
            continue
        name, separator, assembly = value.partition(',')
        if not separator or not owned(name):
            continue
        entry = mapping.get(name)
        if entry is None:
            raise ValueError('Unmapped serialized type reference: ' + value)
        # Preserve version/culture/public-key suffixes, if present.
        _, tail_separator, tail = assembly.partition(',')
        replacement = entry['renamed'] + ', ' + entry['assembly']
        if tail_separator:
            replacement += ',' + tail
        data = replacement.encode('utf-8')
        edits.append((start, padded, struct.pack(endian + 'I', len(data)) + data + b'\0' * (-len(data) % 4)))
    for start, end, replacement in reversed(edits):
        raw = raw[:start] + replacement + raw[end:]
    return raw, len(edits)


def rewrite(data, mapping):
    env = UnityPy.load(data)
    is_bundle = data.startswith(b'UnityFS\0')
    scripts = references = 0
    # UnityPy derives the name of a standalone file from its input bytes.
    before = [(o.assets_file.name if is_bundle else None, o.path_id, o.type.value) for o in env.objects]
    for obj in env.objects:
        if obj.type.name == 'MonoScript':
            tree = obj.read_typetree()
            full = '.'.join(filter(None, (tree['m_Namespace'], tree['m_ClassName'])))
            if not owned(full):
                continue
            entry = mapping.get(full)
            if entry is None:
                raise ValueError('Unmapped MonoScript: ' + full)
            namespace, _, name = entry['renamed'].rpartition('.')
            tree['m_Namespace'] = namespace
            tree['m_ClassName'] = name
            tree['m_Name'] = name
            tree['m_AssemblyName'] = entry['assembly'] + '.dll'
            obj.save_typetree(tree)
            scripts += 1
        elif obj.type.name == 'MonoBehaviour':
            raw = obj.get_raw_data()
            changed, count = rewrite_references(raw, mapping, obj.reader.endian)
            if count:
                obj.set_raw_data(changed)
                references += count
    if not scripts and not references:
        return data, 0, 0
    result = env.file.save(packer='original') if is_bundle else env.file.save()
    reopened = UnityPy.load(result)
    after = [(o.assets_file.name if is_bundle else None, o.path_id, o.type.value) for o in reopened.objects]
    if before != after:
        raise ValueError('Serialized object identities changed during asset rewrite')
    for obj in reopened.objects:
        if obj.type.name == 'MonoScript':
            tree = obj.read_typetree()
            if owned('.'.join(filter(None, (tree['m_Namespace'], tree['m_ClassName'])))):
                raise ValueError('Original MonoScript identity survived serialization')
        elif obj.type.name == 'MonoBehaviour':
            _, count = rewrite_references(obj.get_raw_data(), mapping, obj.reader.endian)
            if count:
                raise ValueError('Original component type reference survived serialization')
    return result, scripts, references


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--root', type=Path, required=True)
    parser.add_argument('--map', type=Path, required=True)
    parser.add_argument('--platform', choices=('android', 'ios'), default='android')
    args = parser.parse_args()
    entries = json.loads(args.map.read_text(encoding='utf-8-sig'))['types']
    mapping = {}
    for entry in entries:
        if entry['original'] in mapping and mapping[entry['original']] != entry:
            raise ValueError('Ambiguous type: ' + entry['original'])
        mapping[entry['original']] = entry
    if args.platform == 'ios':
        data = args.root / 'Data'
        roots = [data] if data.is_dir() else []
    else:
        # Unity may supply either the Gradle root or unityLibrary to the callback.
        root = args.root.parent if args.root.name == 'unityLibrary' else args.root
        roots = list(root.glob('**/assets/bin/Data'))
    if not roots:
        raise ValueError('Built Unity Data folder was not found')
    pending = []
    scripts = references = 0
    obsolete = []
    for root in roots:
        for name, parts in serialized_file_groups(path.name for path in root.iterdir() if path.is_file()):
            chunks = [(root / part).read_bytes() for part in parts]
            original = b''.join(chunks)
            result, s, r = rewrite(original, mapping)
            scripts += s
            references += r
            if result == original:
                continue
            if parts == [name]:
                pending.append((root / name, result))
                continue
            chunk_size = len(chunks[0])
            count = 0
            for offset in range(0, len(result), chunk_size):
                pending.append((root / f'{name}.split{count}', result[offset:offset + chunk_size]))
                count += 1
            obsolete.extend(root / part for part in parts[count:])
    if not scripts:
        raise ValueError('No SDK MonoScripts rewritten; refusing an unverified build')
    # Parse/validate every file before committing any output. Build fails on error.
    for path, data in pending:
        temporary = path.with_name(path.name + '.jitter-tmp')
        temporary.write_bytes(data)
        temporary.replace(path)
    for path in obsolete:
        path.unlink()
    print(f'Serialized asset jitter: {scripts} MonoScripts, {references} type references, {len(pending)} files')


if __name__ == '__main__':
    main()
