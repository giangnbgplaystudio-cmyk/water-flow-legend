"""Minimal reader for Odin Serializer binary format (Sirenix BinaryDataReader) -> nested Python structures.
usage: python odin_binary.py <raw MonoBehaviour/SO .bin>  (finds SerializationData after the Unity header)
"""
import struct, sys, json

E = {1: 'NamedRef', 2: 'Ref', 3: 'NamedStruct', 4: 'Struct', 5: 'End', 6: 'Array', 7: 'EndArray', 8: 'PrimArray',
     9: 'NamedIntRef', 10: 'IntRef', 11: 'NamedExtIdx', 12: 'ExtIdx', 13: 'NamedExtGuid', 14: 'ExtGuid',
     15: 'NamedSByte', 16: 'SByte', 17: 'NamedByte', 18: 'Byte', 19: 'NamedShort', 20: 'Short', 21: 'NamedUShort', 22: 'UShort',
     23: 'NamedInt', 24: 'Int', 25: 'NamedUInt', 26: 'UInt', 27: 'NamedLong', 28: 'Long', 29: 'NamedULong', 30: 'ULong',
     31: 'NamedFloat', 32: 'Float', 33: 'NamedDouble', 34: 'Double', 35: 'NamedDecimal', 36: 'Decimal', 37: 'NamedChar', 38: 'Char',
     39: 'NamedString', 40: 'String', 41: 'NamedGuid', 42: 'Guid', 43: 'NamedBool', 44: 'Bool', 45: 'NamedNull', 46: 'Null',
     47: 'TypeName', 48: 'TypeID', 49: 'EOS', 50: 'NamedExtStr', 51: 'ExtStr'}
SCAL = {'SByte': ('<b', 1), 'Byte': ('<B', 1), 'Short': ('<h', 2), 'UShort': ('<H', 2), 'Int': ('<i', 4), 'UInt': ('<I', 4),
        'Long': ('<q', 8), 'ULong': ('<Q', 8), 'Float': ('<f', 4), 'Double': ('<d', 8), 'Bool': ('<?', 1)}


class Reader:
    def __init__(s, b): s.b = b; s.o = 0; s.types = {}
    def u8(s): v = s.b[s.o]; s.o += 1; return v
    def un(s, f, n): v, = struct.unpack_from(f, s.b, s.o); s.o += n; return v
    def string(s):
        flag = s.u8(); n = s.un('<i', 4)
        if flag == 0: v = s.b[s.o:s.o + n].decode('latin1'); s.o += n
        else: v = s.b[s.o:s.o + 2 * n].decode('utf-16-le'); s.o += 2 * n
        return v
    def typeentry(s):
        t = E.get(s.u8())
        if t == 'TypeName':
            i = s.un('<i', 4); name = s.string(); s.types[i] = name; return name
        if t == 'TypeID': return s.types.get(s.un('<i', 4))
        if t == 'Null': return None
        raise ValueError(f'type entry {t} @ {s.o}')

    def read_node_body(s):
        items = []
        while s.o < len(s.b):
            name, val, end = s.entry()
            if end: break
            items.append((name, val))
        return items

    def entry(s):
        t = E.get(s.u8())
        if t is None: raise ValueError(f'bad entry @ {s.o - 1}')
        named = t.startswith('Named')
        base = t[5:] if named else t
        name = s.string() if named else None
        if base in ('End', 'EndArray', 'EOS'): return None, None, True
        if base in ('Ref', 'Struct'):
            ty = s.typeentry()
            nid = s.un('<i', 4) if base == 'Ref' else None
            return name, {'$type': ty, '$id': nid, 'items': s.read_node_body()}, False
        if base == 'Array':
            n = s.un('<q', 8)
            return name, {'$array': n, 'items': s.read_node_body()}, False
        if t == 'PrimArray':
            n = s.un('<i', 4); bpe = s.un('<i', 4); data = s.b[s.o:s.o + n * bpe]; s.o += n * bpe
            return name, {'$prim': data.hex(), 'n': n, 'bpe': bpe}, False
        if base in SCAL:
            f, n = SCAL[base]; return name, s.un(f, n), False
        if base == 'String': return name, s.string(), False
        if base == 'Null': return name, None, False
        if base in ('IntRef',): return name, {'$ref': s.un('<i', 4)}, False
        if base in ('ExtIdx',): return name, {'$ext': s.un('<i', 4)}, False
        if base == 'Guid': v = s.b[s.o:s.o + 16].hex(); s.o += 16; return name, v, False
        if base == 'ExtStr': return name, {'$extstr': s.string()}, False
        if base == 'Char': return name, chr(s.un('<H', 2)), False
        if base == 'Decimal': v = s.b[s.o:s.o + 16].hex(); s.o += 16; return name, v, False
        raise ValueError(f'unhandled {t} @ {s.o}')

    def read_all(s):
        out = []
        while s.o < len(s.b):
            name, val, end = s.entry()
            if end: break
            out.append((name, val))
        return out


def odin_payload(raw, header_name_offset=28):
    o = header_name_offset
    n, = struct.unpack_from('<i', raw, o); o += 4 + n; o = (o + 3) & ~3
    fmt, nbytes = struct.unpack_from('<ii', raw, o); o += 8
    return raw[o:o + nbytes]


def simplify(v):
    if isinstance(v, dict) and 'items' in v:
        items = v['items']
        if all(k is not None for k, _ in items) and items:
            return {k: simplify(x) for k, x in items}
        return [simplify(x) if k is None else {k: simplify(x)} for k, x in items]
    return v


if __name__ == '__main__':
    raw = open(sys.argv[1], 'rb').read()
    p = odin_payload(raw)
    r = Reader(p)
    tree = [(k, simplify(v)) for k, v in r.read_all()]
    print(json.dumps(tree, indent=1, default=str)[:int(sys.argv[2]) if len(sys.argv) > 2 else 6000])
