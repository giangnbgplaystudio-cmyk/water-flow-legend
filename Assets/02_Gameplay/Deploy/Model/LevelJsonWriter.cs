using System;
using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Text;

namespace WaterFlow
{
    /// <summary>
    /// Ghi JSON thuần C# cho các class dữ liệu màn (public field, [Serializable], List / mảng, int / float / bool / string / enum).
    /// Kết quả đọc được bằng UnityEngine.JsonUtility.FromJson (cùng tên field). Object chỉ gồm field đơn giản được ghi trên 1 dòng.
    /// </summary>
    public static class LevelJsonWriter
    {
        public static string Write(object o)
        {
            var sb = new StringBuilder();
            WriteValue(sb, o, 0);
            sb.Append('\n');
            return sb.ToString();
        }

        static FieldInfo[] Fields(Type t) => t.GetFields(BindingFlags.Public | BindingFlags.Instance);

        /// <summary>Các field phải ghi của một object.</summary>
        static FieldInfo[] Written(object o) =>
            Array.FindAll(Fields(o.GetType()), f => !(f.IsDefined(typeof(OmitZeroAttribute), false) && (f.GetValue(o) is float v && v == 0f || f.GetValue(o) is string s && s.Length == 0)));

        static bool IsSimple(Type t) =>
            t.IsPrimitive || t.IsEnum || t == typeof(string) || t == typeof(decimal);

        static bool IsFlat(object o)
        {
            if (o == null) return true;
            var t = o.GetType();
            if (IsSimple(t)) return true;
            if (o is IList list)
            {
                foreach (var x in list) if (x != null && !IsSimple(x.GetType())) return false;
                return true;
            }
            foreach (var f in Fields(t))
            {
                var v = f.GetValue(o);
                if (v == null) continue;
                if (!IsSimple(v.GetType())) return false;
            }
            return true;
        }

        static void Indent(StringBuilder sb, int n) { sb.Append(' ', n * 2); }

        static void WriteValue(StringBuilder sb, object v, int ind)
        {
            if (v == null) { sb.Append("null"); return; }
            var t = v.GetType();
            if (v is string s) { WriteString(sb, s); return; }
            if (v is bool b) { sb.Append(b ? "true" : "false"); return; }
            if (t.IsEnum) { sb.Append(Convert.ToInt32(v, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture)); return; }
            if (v is float f) { sb.Append(FormatFloat(f)); return; }
            if (v is double d) { sb.Append(FormatFloat((float)d)); return; }
            if (t.IsPrimitive) { sb.Append(Convert.ToString(v, CultureInfo.InvariantCulture)); return; }
            if (v is IList list) { WriteList(sb, list, ind); return; }
            WriteObject(sb, v, ind);
        }

        static void WriteList(StringBuilder sb, IList list, int ind)
        {
            if (list.Count == 0) { sb.Append("[]"); return; }
            if (IsFlat(list))
            {
                sb.Append('[');
                for (int i = 0; i < list.Count; i++) { if (i > 0) sb.Append(", "); WriteValue(sb, list[i], ind); }
                sb.Append(']');
                return;
            }
            sb.Append("[\n");
            for (int i = 0; i < list.Count; i++)
            {
                Indent(sb, ind + 1);
                WriteValue(sb, list[i], ind + 1);
                if (i < list.Count - 1) sb.Append(',');
                sb.Append('\n');
            }
            Indent(sb, ind); sb.Append(']');
        }

        static void WriteObject(StringBuilder sb, object o, int ind)
        {
            var fields = Written(o);
            if (IsFlat(o))
            {
                sb.Append('{');
                for (int i = 0; i < fields.Length; i++)
                {
                    if (i > 0) sb.Append(", ");
                    WriteString(sb, fields[i].Name); sb.Append(": ");
                    WriteValue(sb, fields[i].GetValue(o), ind);
                }
                sb.Append('}');
                return;
            }
            sb.Append("{\n");
            for (int i = 0; i < fields.Length; i++)
            {
                Indent(sb, ind + 1);
                WriteString(sb, fields[i].Name); sb.Append(": ");
                WriteValue(sb, fields[i].GetValue(o), ind + 1);
                if (i < fields.Length - 1) sb.Append(',');
                sb.Append('\n');
            }
            Indent(sb, ind); sb.Append('}');
        }

        public static string FormatFloat(float f)
        {
            if (float.IsNaN(f) || float.IsInfinity(f)) return "0";
            double r = Math.Round(f, 3);
            if (r == 0) r = 0; // bỏ -0
            return r.ToString("0.###", CultureInfo.InvariantCulture);
        }

        static void WriteString(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }
    }
}
