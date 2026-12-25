#!/usr/bin/env python3
"""Audit Android packages or exported Gradle projects for SDK names."""
import argparse
import collections
import hashlib
import io
import json
import os
from pathlib import Path
import re
import struct
import sys
import zipfile


RECEIVER = b'VoodooReferrerReceiver'
DATA_PREFIX = 'assets/bin/Data/'
METADATA = 'Managed/Metadata/global-metadata.dat'


def metadata_sections(metadata):
    if len(metadata) < 8 or struct.unpack_from('<I', metadata)[0] != 0xFAB11BAF:
        raise SystemExit('Unrecognized IL2CPP metadata header; audit cannot pass.')
    version = struct.unpack_from('<I', metadata, 4)[0]
    if version == 39:
        stride = 12  # offset, byte size, entry count
    elif 0 < version <= 31:
        stride = 8  # offset, byte size
    else:
        raise SystemExit(f'Unsupported IL2CPP metadata version {version}; audit cannot pass.')
    header_size = 8 + 3 * stride
    if len(metadata) < header_size:
        raise SystemExit('Truncated IL2CPP metadata header; audit cannot pass.')
    sections = []
    for position in range(8, header_size, stride):
        offset, size = struct.unpack_from('<II', metadata, position)
        if offset + size > len(metadata) or (size and offset < header_size):
            raise SystemExit('Invalid IL2CPP metadata section bounds; audit cannot pass.')
        sections.append(metadata[offset:offset + size])
    return version, sections


def string_literals(version, table, data):
    if version == 39:
        # Unity stores a final offset so adjacent offsets also bound the last literal.
        if len(table) % 4 or len(table) < 4:
            raise SystemExit('Invalid literal offset table; audit cannot pass.')
        offsets = (offset for offset, in struct.iter_unpack('<I', table))
        start = next(offsets)
        if start > len(data):
            raise SystemExit('Invalid literal bounds; audit cannot pass.')
        for end in offsets:
            if not start <= end <= len(data):
                raise SystemExit('Invalid literal bounds; audit cannot pass.')
            yield data[start:end]
            start = end
        return
    if len(table) % 8:
        raise SystemExit('Invalid literal table; audit cannot pass.')
    for length, start in struct.iter_unpack('<II', table):
        if start + length > len(data):
            raise SystemExit('Invalid literal bounds; audit cannot pass.')
        yield data[start:start + length]


def contains_original_receiver(name, read, layout):
    if name.endswith('.dex'):
        return RECEIVER in read(name)
    if layout == 'gradle':
        if name.endswith(('.java', '.kt', '/AndroidManifest.xml')):
            return RECEIVER in read(name)
        if name.endswith('.jar'):
            with zipfile.ZipFile(io.BytesIO(read(name))) as jar:
                return any(RECEIVER in entry.encode() or RECEIVER in jar.read(entry)
                           for entry in jar.namelist() if entry.endswith('.class'))
    return False


def audit(args, names, read, layout):
    prefix = {'apk': '', 'aab': r'[^/]+/', 'gradle': r'[^/]+/src/main/'}[layout]
    player_files = sorted(name for name in names if re.match(prefix + DATA_PREFIX, name))
    metadata_pattern = prefix + re.escape(DATA_PREFIX + METADATA)
    metadata_paths = [name for name in player_files if re.fullmatch(metadata_pattern, name)]
    if len(metadata_paths) != 1:
        raise SystemExit(f'Expected one IL2CPP metadata file, found {len(metadata_paths)}; audit cannot pass.')
    metadata = read(metadata_paths[0])
    version, (literal_table, literal_data, string_data) = metadata_sections(metadata)
    roots = ('Voodoo.Tiny.Sauce', 'Voodoo.Sauce', 'Voodoo.Analytics', 'VoodooPackages.TinySauce')
    counts = {root: {encoding: metadata.count(root.encode(encoding))
                     for encoding in ('utf-8', 'utf-16le')} for root in roots}
    paths = {path: metadata.count(path.encode()) for path in
             ('Assets/VoodooPackages/TinySauce/', 'Assets\\VoodooPackages\\TinySauce\\')}
    pattern = rb'(?:Voodoo\.Tiny\.Sauce|Voodoo\.Sauce|Voodoo\.Analytics|VoodooPackages\.TinySauce)(?:\.[A-Za-z0-9_`]+)*'
    visible = collections.Counter(match.decode() for match in re.findall(pattern, metadata))
    if not string_data:
        raise SystemExit('Invalid IL2CPP symbol table; audit cannot pass.')
    symbols = set(string_data.split(b'\0'))
    original_assembly_visible = bool(symbols & {b'TinySauce', b'TinySauce.dll', b'Voodoo.Runtime.Foundation', b'Voodoo.Runtime.Foundation.dll'})
    generated_assemblies = sorted(s.decode() for s in symbols if re.fullmatch(rb'A[a-z2-7]{12}', s) and s + b'.dll' in symbols)
    expected_missing = args.expected_assembly is not None and args.expected_assembly not in generated_assemblies
    # Custom attribute blobs are outside both the symbols and literal tables.
    raw_brand_counts = {brand: {encoding: metadata.lower().count(brand.lower().encode(encoding))
                              for encoding in ('utf-8', 'utf-16le')}
                        for brand in ('Voodoo', 'TinySauce')}
    # Report fingerprints rather than swallowing adjacent length-delimited literals.
    ts_pattern = rb'TSDebug|TSEventSystem(?:New)?|TSSceneLoader|TSVersion'
    ts_utf16_pattern = b'|'.join(b''.join(bytes((c, 0)) for c in name)
                                for name in (b'TSDebug', b'TSEventSystem', b'TSSceneLoader', b'TSVersion'))
    ts_matches = sorted(set(m.decode() for m in re.findall(ts_pattern, metadata, re.I)) |
                        set(m.decode('utf-16le') for m in re.findall(ts_utf16_pattern, metadata, re.I)))
    # Include accessors/backing fields and compiler-generated names containing these
    # fingerprints, so a regression cannot pass simply by renaming the outer type.
    member_fingerprints = (b'sauceSettings', b'InitTracking', b'AdTrackingInit', b'InstantiateGameAnalytics')
    member_matches = sorted(s.decode(errors='replace') for s in symbols
                            if any(name in s for name in member_fingerprints))
    identifier_leaks = []
    if args.require_identifier_jitter:
        identifier_leaks.extend('Known SDK member: ' + name for name in member_matches)
        identifier_leaks.extend('Known SDK TS identifier: ' + name for name in ts_matches)
        for brand, occurrences in raw_brand_counts.items():
            if any(occurrences.values()):
                identifier_leaks.append('Readable ' + brand + ' in full metadata: ' + str(occurrences))
        identifier_leaks.extend(s.decode(errors='replace') for s in symbols if re.search(rb'voodoo|tinysauce', s, re.I))
        for value in string_literals(version, literal_table, literal_data):
            if re.search(rb'voodoo|tinysauce', value, re.I):
                identifier_leaks.append(value.decode(errors='replace'))
        for name in names:
            if contains_original_receiver(name, read, layout):
                identifier_leaks.append('Original Android referrer receiver in ' + name)
    asset_leaks = []
    if args.require_asset_jitter:
        if os.environ.get('TINYSAUCE_JITTER_PYTHON_PACKAGES'):
            # Isolated Python omits the script directory, including this sibling module.
            sys.path.insert(0, str(Path(__file__).resolve().parent))
        from rewrite_assets import owned, rewrite_references, serialized_file_groups
        import UnityPy
        script_count = 0
        for name, parts in serialized_file_groups(player_files):
            for obj in UnityPy.load(b''.join(read(part) for part in parts)).objects:
                if args.require_identifier_jitter and re.search(rb'voodoo|tinysauce|TSPreloadScene|TSDebug[A-Za-z0-9_]*|TSEventSystem(?:New)?|TSSceneLoader|TSVersion', obj.get_raw_data(), re.I):
                    asset_leaks.append('Branded serialized data in ' + name + ': ' + obj.type.name + ' #' + str(obj.path_id))
                if b'Assets/VoodooPackages/TinySauce/Preload/Scene/TSPreloadScene.unity' in obj.get_raw_data():
                    asset_leaks.append('Original preload scene path in ' + name)
                if obj.type.name == 'MonoScript':
                    script_count += 1
                    tree = obj.read_typetree()
                    full = '.'.join(filter(None, (tree['m_Namespace'], tree['m_ClassName'])))
                    if owned(full):
                        asset_leaks.append(full)
                elif obj.type.name == 'MonoBehaviour':
                    try:
                        rewrite_references(obj.get_raw_data(), {}, obj.reader.endian)
                    except ValueError as error:
                        asset_leaks.append(str(error))
        if not script_count:
            raise SystemExit('No MonoScripts inspected; audit cannot pass.')
    report = {
        ('apk' if layout == 'apk' else 'artifact'): str(args.artifact),
        'metadata_sha256': hashlib.sha256(metadata).hexdigest(),
        'namespace_occurrences': counts,
        'source_path_occurrences': paths,
        'visible_sdk_names': dict(sorted(visible.items())),
        'original_assembly_visible': original_assembly_visible,
        'generated_assemblies': generated_assemblies,
        'known_ts_identifiers': ts_matches,
        'known_sdk_members': member_matches,
        'full_metadata_brand_occurrences': raw_brand_counts,
        'identifier_leaks': sorted(set(identifier_leaks)) if args.require_identifier_jitter else None,
        'serialized_asset_leaks': sorted(set(asset_leaks)) if args.require_asset_jitter else None,
        'note': ('Static inspection of exported Gradle inputs. Audit the packaged APK or AAB after running Gradle.'
                 if layout == 'gradle' else 'Static inspection only; not a runtime test.')
    }
    print(json.dumps(report, indent=2))
    failed = (identifier_leaks or asset_leaks or any(sum(v.values()) for v in counts.values()) or
              any(paths.values()) or expected_missing or
              (args.require_assembly_jitter and (original_assembly_visible or not generated_assemblies)))
    return 1 if failed else 0


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('artifact', type=Path, help='APK, AAB, or exported Gradle project')
    parser.add_argument('--require-assembly-jitter', action='store_true')
    parser.add_argument('--require-identifier-jitter', action='store_true', help='Reject branded symbols, literals and Android receiver names')
    parser.add_argument('--require-asset-jitter', action='store_true', help='Inspect serialized player assets (requires UnityPy)')
    parser.add_argument('--expected-assembly', help='Require this generated assembly and DLL name')
    args = parser.parse_args()
    if args.artifact.is_dir():
        if (not any((args.artifact / name).is_file() for name in ('settings.gradle', 'settings.gradle.kts')) or
                not (args.artifact / 'unityLibrary').is_dir()):
            raise SystemExit('Expected a Unity Gradle project; audit cannot pass.')
        names = [path.relative_to(args.artifact).as_posix() for path in args.artifact.rglob('*') if path.is_file()]
        return audit(args, names, lambda name: (args.artifact / name).read_bytes(), 'gradle')
    layout = 'aab' if args.artifact.suffix.lower() == '.aab' else 'apk'
    with zipfile.ZipFile(args.artifact) as archive:
        return audit(args, archive.namelist(), archive.read, layout)


if __name__ == '__main__':
    raise SystemExit(main())
