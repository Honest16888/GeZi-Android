// GeZiMobile 移植垫片：用 System.Text.Json 复刻 .NET Framework JavaScriptSerializer 的对象模型。
// 实测行为（net48 + System.Web.Extensions）：
//   整数 -> Int32 / Int64，小数 -> Decimal，数组 -> object[]，对象 -> Dictionary<string,object>，null -> null。
// 上层 PanJson / QuarkClient 只按这些类型做分支判断，故语义等价即可。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace System.Web.Script.Serialization
{
    public sealed class JavaScriptSerializer
    {
        public int MaxJsonLength { get; set; } = 2097152;

        public object DeserializeObject(string json)
        {
            if (json == null) throw new ArgumentNullException("json");
            using (var doc = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                AllowTrailingCommas = true,
                CommentHandling = JsonCommentHandling.Skip
            }))
            {
                return ConvertEl(doc.RootElement);
            }
        }

        private static object ConvertEl(JsonElement el)
        {
            switch (el.ValueKind)
            {
                case JsonValueKind.Object:
                    var dict = new Dictionary<string, object>(StringComparer.Ordinal);
                    foreach (var p in el.EnumerateObject())
                        dict[p.Name] = ConvertEl(p.Value);
                    return dict;
                case JsonValueKind.Array:
                    var arr = new object[el.GetArrayLength()];
                    int i = 0;
                    foreach (var item in el.EnumerateArray())
                        arr[i++] = ConvertEl(item);
                    return arr;
                case JsonValueKind.String:
                    return el.GetString();
                case JsonValueKind.True:
                    return true;
                case JsonValueKind.False:
                    return false;
                case JsonValueKind.Null:
                case JsonValueKind.Undefined:
                    return null;
                case JsonValueKind.Number:
                    // 与 JavaScriptSerializer 一致：整数 -> int/long，小数 -> decimal
                    if (el.TryGetInt32(out int i32)) return i32;
                    if (el.TryGetInt64(out long i64)) return i64;
                    if (el.TryGetDecimal(out decimal dec)) return dec;
                    return el.GetDouble();
                default:
                    throw new InvalidOperationException("Unsupported JSON value kind: " + el.ValueKind);
            }
        }

        public string Serialize(object obj)
        {
            var sb = new StringBuilder(Math.Min(4096, MaxJsonLength));
            Write(sb, obj);
            return sb.ToString();
        }

        private static void Write(StringBuilder sb, object o)
        {
            if (o == null) { sb.Append("null"); return; }
            if (o is string s) { WriteString(sb, s); return; }
            if (o is bool b) { sb.Append(b ? "true" : "false"); return; }
            if (o is int || o is long || o is short || o is byte || o is uint || o is ulong || o is ushort || o is sbyte)
            {
                sb.Append(Convert.ToString(o, CultureInfo.InvariantCulture));
                return;
            }
            if (o is float f) { sb.Append(f.ToString("R", CultureInfo.InvariantCulture)); return; }
            if (o is double d) { sb.Append(d.ToString("R", CultureInfo.InvariantCulture)); return; }
            if (o is decimal m) { sb.Append(m.ToString(CultureInfo.InvariantCulture)); return; }
            if (o is DateTime dt) { WriteString(sb, dt.ToString("yyyy-MM-ddTHH:mm:ss.fffK", CultureInfo.InvariantCulture)); return; }
            if (o is IDictionary dict)
            {
                sb.Append('{');
                bool first = true;
                foreach (DictionaryEntry kv in dict)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    WriteString(sb, Convert.ToString(kv.Key, CultureInfo.InvariantCulture));
                    sb.Append(':');
                    Write(sb, kv.Value);
                }
                sb.Append('}');
                return;
            }
            if (o is IEnumerable en)
            {
                sb.Append('[');
                bool first = true;
                foreach (var item in en)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    Write(sb, item);
                }
                sb.Append(']');
                return;
            }
            // 兜底：匿名类型 / POCO —— 反射属性序列化
            sb.Append('{');
            bool firstProp = true;
            var t = o.GetType();
            if (t.IsPrimitive) { WriteString(sb, Convert.ToString(o, CultureInfo.InvariantCulture)); return; }
            foreach (var pi in t.GetProperties())
            {
                if (!pi.CanRead || pi.GetIndexParameters().Length > 0) continue;
                if (!firstProp) sb.Append(',');
                firstProp = false;
                WriteString(sb, pi.Name);
                sb.Append(':');
                Write(sb, pi.GetValue(o));
            }
            sb.Append('}');
        }

        private static void WriteString(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }
    }
}
