using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;

namespace PassportCheckerReborn.Config;

public static class ConfigJson
{
    private static readonly JsonSerializer Serializer = JsonSerializer.Create(new JsonSerializerSettings
    {
        TypeNameHandling = TypeNameHandling.None,
        ObjectCreationHandling = ObjectCreationHandling.Replace,
        NullValueHandling = NullValueHandling.Include,
        DateParseHandling = DateParseHandling.None,
        Culture = CultureInfo.InvariantCulture,
        Converters = { new ColorJsonConverter(), new StringEnumConverter() },
    });

    public static JObject ParseObject(string text)
    {
        using var reader = new JsonTextReader(new StringReader(text)) { DateParseHandling = DateParseHandling.None };
        var root = JObject.Load(reader);
        while (reader.Read())
        {
            if (reader.TokenType != JsonToken.Comment)
            {
                throw new JsonReaderException("The file has content after its end.");
            }
        }

        return root;
    }

    public static JToken ToToken(object? value)
    {
        return value == null ? JValue.CreateNull() : JToken.FromObject(value, Serializer);
    }

    public static object? ToValue(JToken token, Type type)
    {
        return token.Type == JTokenType.Null ? null : token.ToObject(type, Serializer);
    }

    public static string Write(JToken token, bool indented)
    {
        return token.ToString(indented ? Formatting.Indented : Formatting.None);
    }

    public static JObject Sorted(JObject source)
    {
        var properties = new List<JProperty>(source.Properties());
        properties.Sort(static (a, b) => string.CompareOrdinal(a.Name, b.Name));
        var result = new JObject();
        foreach (var property in properties)
        {
            result.Add(property.Name, property.Value.DeepClone());
        }

        return result;
    }

    public static string Format(object? value)
    {
        return value switch
        {
            null => "null",
            bool flag => flag ? "true" : "false",
            string text => text,
            Enum choice => choice.ToString(),
            Vector4 color => ColorJsonConverter.Format(color),
            IFormattable number when value.GetType().IsPrimitive => number.ToString(null, CultureInfo.InvariantCulture),
            _ => Write(ToToken(value), false),
        };
    }

    public static bool TryParse(ConfigSetting setting, string text, out object? value, out string error)
    {
        value = null;
        error = string.Empty;
        var type = setting.ValueType;
        var trimmed = text.Trim();
        try
        {
            if (type == typeof(string))
            {
                value = text;
                return true;
            }

            if (type == typeof(bool))
            {
                value = trimmed.ToLowerInvariant() switch
                {
                    "true" or "on" => true,
                    "false" or "off" => false,
                    _ => null,
                };
                error = value == null ? $"'{text}' is not true, false, on or off." : string.Empty;
                return value != null;
            }

            if (type.IsEnum)
            {
                if (Enum.TryParse(type, trimmed, true, out value))
                {
                    return true;
                }

                error = $"'{text}' is not one of: {string.Join(", ", Enum.GetNames(type))}.";
                return false;
            }

            if (type == typeof(Vector4))
            {
                if (ColorJsonConverter.TryParse(trimmed, out var color))
                {
                    value = color;
                    return true;
                }

                error = $"'{text}' is not a color such as #024A8A.";
                return false;
            }

            value = type.IsPrimitive
                ? Convert.ChangeType(trimmed, type, CultureInfo.InvariantCulture)
                : ToValue(JToken.Parse(trimmed), type);
            return true;
        }
        catch (Exception ex)
        {
            error = $"'{text}' can't be used for {setting.Path}: {ex.Message}";
            return false;
        }
    }
}
