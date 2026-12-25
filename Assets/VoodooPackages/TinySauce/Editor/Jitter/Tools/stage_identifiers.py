"""Staging-only renames for serialized members, Resources keys and Android classes."""
import hashlib
from pathlib import Path
import re
import struct
import zipfile

MEMBERS = (
    'DefaultVoodooAnalyticsHttpClient', 'VoodooSauceVersion', 'OnPressVoodooLearnMore',
    'voodooPrivacyLink', 'VoodooLearnMoreButton', 'voodooLearnMoreText',
    'UseVoodooAnalytics', 'GetVoodooAnalyticsLogs', 'IsVoodooAnalyticsLog',
    'VoodooAnalyticsWrapperName', 'VOODOO_ANALYTICS_WRAPPER_NAME',
    'UseVoodooTune', 'useVoodooTune', 'useVoodooAnalytics', 'VoodooAnalytics')
TOKENS = re.compile(r'//[^\r\n]*|/\*[\s\S]*?\*/|@"(?:""|[^"])*"|"(?:\\.|[^"\\])*"|[A-Za-z_][A-Za-z_0-9]*')
BRAND = re.compile(r'voodoo|tinysauce|TSPreloadScene|TSDebug[A-Za-z0-9_]*|TSEventSystem(?:New)?|TSSceneLoader', re.I)
JAVA_NAME = 'io/voodoo/referrer/VoodooReferrerReceiver'


def alias(seed, name):
    return 'J' + hashlib.sha256((seed + '|' + name).encode()).hexdigest()[:16]


def source_members(text, names):
    def token(m):
        value = m.group()
        if value in names:
            return names[value]
        if value.startswith('"') and value.endswith('"') and value[1:-1] in names:
            return '"' + names[value[1:-1]] + '"'
        return value
    return TOKENS.sub(token, text)


def classfile(data, old, new):
    """Rewrite JVM UTF8 constants, preserving indices, bytecode and attributes."""
    if data[:4] != b'\xca\xfe\xba\xbe':
        raise ValueError('Invalid JVM class')
    count = struct.unpack_from('>H', data, 8)[0]
    out = bytearray(data[:10]); pos = 10; index = 1
    sizes = {3: 4, 4: 4, 5: 8, 6: 8, 7: 2, 8: 2, 9: 4, 10: 4, 11: 4,
             12: 4, 15: 3, 16: 2, 17: 4, 18: 4, 19: 2, 20: 2}
    while index < count:
        tag = data[pos]; pos += 1; out.append(tag)
        if tag == 1:
            length = struct.unpack_from('>H', data, pos)[0]; pos += 2
            value = data[pos:pos+length]; pos += length
            value = value.replace(old.encode(), new.encode()).replace(b'VoodooReferrerReceiver.java', (new.rsplit('/', 1)[-1] + '.java').encode())
            out.extend(struct.pack('>H', len(value))); out.extend(value)
        else:
            if tag not in sizes:
                raise ValueError('Unsupported JVM constant tag: ' + str(tag))
            size = sizes[tag]; out.extend(data[pos:pos+size]); pos += size
            if tag in (5, 6): index += 1
        index += 1
    out.extend(data[pos:])
    return bytes(out)


def replace_font(stage):
    fonts = stage / 'Assets/VoodooPackages/TinySauce/Internal/Fonts'
    old = fonts / 'Voodoo_Casual-Bold.ttf'
    new = fonts / 'Roboto-Regular.ttf'
    if not old.exists():
        return
    if not new.exists():
        raise ValueError('Roboto replacement font is missing')
    def guid(path):
        match = re.search(r'^guid: ([0-9a-f]{32})$', Path(str(path) + '.meta').read_text(), re.M)
        if not match: raise ValueError('Font GUID missing: ' + str(path))
        return match[1]
    old_guid, new_guid = guid(old), guid(new)
    for root in (stage / 'Assets', stage / 'Packages'):
        for path in root.rglob('*'):
            if not path.is_file() or path.suffix not in ('.prefab', '.unity', '.asset', '.mat'):
                continue
            raw = path.read_bytes()
            if old_guid.encode() not in raw and b'Voodoo Casual' not in raw and b'Voodoo_Casual' not in raw:
                continue
            if not raw.startswith((b'%YAML', b'\xef\xbb\xbf%YAML')):
                raise ValueError('Binary font reference requires text serialization: ' + str(path))
            raw = raw.replace(old_guid.encode(), new_guid.encode())
            raw = raw.replace(b'Voodoo Casual', b'Roboto').replace(b'Voodoo_Casual-Bold', b'Roboto-Regular')
            path.write_bytes(raw)
    # Remove only the staged original so it cannot be bundled via dependencies.
    old.unlink()
    Path(str(old) + '.meta').unlink()


def prepare(stage, seed):
    stage = Path(stage)
    replace_font(stage)
    names = {name: alias(seed, 'member:' + name) for name in MEMBERS}
    resources = alias(seed, 'resources')
    java = 'io/' + alias(seed, 'package').lower() + '/' + alias(seed, 'receiver')
    replacements = {
        '"TinySauce/Settings"': '"' + resources + '/Settings"',
        '"TinySauce/CurrencySettings"': '"' + resources + '/CurrencySettings"',
        'Assets/Resources/TinySauce': 'Assets/Resources/' + resources,
        'CreateFolder("Assets/Resources", "TinySauce")': 'CreateFolder("Assets/Resources", "' + resources + '")',
        JAVA_NAME: java,
        JAVA_NAME.replace('/', '.'): java.replace('/', '.'),
    }
    # Rename known SDK Resources prefabs together with their exact loader keys.
    for root in (stage / 'Assets', stage / 'Packages'):
        for prefab in list(root.glob('**/Resources/**/*.prefab')):
            if not re.fullmatch(r'TSDebug[A-Za-z0-9_]*|TSEventSystem(?:New)?', prefab.stem):
                continue
            key = prefab.as_posix().rsplit('/Resources/', 1)[1][:-7]
            target = prefab.with_name(alias(seed, 'resource:' + key) + '.prefab')
            if target.exists(): raise ValueError('Resource alias collision')
            new_key = target.as_posix().rsplit('/Resources/', 1)[1][:-7]
            replacements['"' + key + '"'] = '"' + new_key + '"'
            replacements[prefab.relative_to(stage).as_posix()] = target.relative_to(stage).as_posix()
            prefab.rename(target)
            meta = Path(str(prefab) + '.meta')
            if meta.exists(): meta.rename(Path(str(target) + '.meta'))
    for root in (stage / 'Assets', stage / 'Packages'):
        for path in list(root.rglob('*')):
            if not path.is_file() or '/Editor/Jitter/' in path.as_posix():
                continue
            if path.suffix not in ('.cs', '.unity', '.prefab', '.asset', '.lighting', '.xml', '.pro', '.txt'):
                continue
            raw = path.read_bytes()
            try: text = raw.decode('utf-8')
            except UnicodeDecodeError:
                continue
            original = text
            if path.suffix == '.cs':
                text = source_members(text, names)
            elif path.suffix in ('.unity', '.prefab', '.asset', '.lighting'):
                # Serialized field keys and UnityEvent method names must follow source renames.
                text = re.sub(r'(?m)^(\s*)([A-Za-z_][A-Za-z_0-9]*)(:)',
                              lambda m: m[1] + names.get(m[2], m[2]) + m[3], text)
                text = re.sub(r'(?m)^(\s*m_MethodName:\s*)(\w+)',
                              lambda m: m[1] + names.get(m[2], m[2]), text)
                # Prefab-instance overrides can restore the original name after
                # the source prefab's m_Name has been rewritten.
                text = re.sub(r'(?m)^( *propertyPath: m_Name\r?\n *value: *)([^\r\n]*)',
                              lambda m: m[1] + (alias(seed, 'object:' + m[2]) if BRAND.search(m[2]) else m[2]), text)
                if path.name == 'GDPRPartnersPopup.prefab':
                    text = re.sub(r'(?m)^( *m_Text: *)Voodoo(?=\r?$)', r'\1Privacy', text)
                text = re.sub(r'(?m)^(\s*m_Name: *)([^\r\n]*)',
                              lambda m: m[1] + (alias(seed, 'object:' + m[2]) if BRAND.search(m[2]) else m[2]), text)
            if path.suffix == '.cs':
                text = re.sub(r'(new\s+GameObject\(\s*")([^"\r\n]+)(")',
                              lambda m: m[1] + (alias(seed, 'object:' + m[2]) if BRAND.search(m[2]) else m[2]) + m[3], text)
                text = re.sub(r'(\.Find(?:Child)?\(\s*")([^"\r\n]+)(")',
                              lambda m: m[1] + (alias(seed, 'object:' + m[2]) if BRAND.search(m[2]) else m[2]) + m[3], text)
            # Match complete resource keys, never persistence keys or endpoint URLs.
            for old, new in replacements.items():
                text = text.replace(old, new)
            if text != original:
                path.write_bytes(text.encode('utf-8'))
        for directory in list(root.glob('**/Resources/TinySauce')):
            target = directory.with_name(resources)
            if target.exists(): raise ValueError('Resource alias collision')
            directory.rename(target)
            meta = Path(str(directory) + '.meta')
            if meta.exists(): meta.rename(Path(str(target) + '.meta'))
    jar = stage / 'Assets/VoodooPackages/TinySauce/Analytics/Common/3rdParty/Referrer/Android/Plugin/voodoo-referrerreceiver.jar'
    if jar.exists():
        temporary = jar.with_suffix('.jitter-tmp')
        with zipfile.ZipFile(jar) as source, zipfile.ZipFile(temporary, 'w', zipfile.ZIP_DEFLATED) as target:
            for name in source.namelist():
                if name.upper().endswith(('.SF', '.RSA', '.DSA')):
                    raise ValueError('Signed receiver JAR cannot be rewritten')
                data = source.read(name)
                if name.endswith('.class'): data = classfile(data, JAVA_NAME, java)
                target.writestr(name.replace(JAVA_NAME, java), data)
        temporary.replace(jar)
    return {'members': names, 'resources': resources, 'receiver': java}
