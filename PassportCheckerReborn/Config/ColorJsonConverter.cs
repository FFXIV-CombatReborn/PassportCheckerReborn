using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Globalization;
using System.Numerics;

namespace PassportCheckerReborn.Config;

public sealed class ColorJsonConverter : JsonConverter<Vector4>
{
    public override void WriteJson(JsonWriter writer, Vector4 value, JsonSerializer serializer)
    {
        writer.WriteValue(Format(value));
    }

    public override Vector4 ReadJson(JsonReader reader, Type objectType, Vector4 existingValue, bool hasExistingValue, JsonSerializer serializer)
    {
        var token = JToken.Load(reader);
        if (token.Type == JTokenType.String && TryParse(token.Value<string>()!, out var color))
        {
            return color;
        }

        if (token is JObject components && components["X"] != null && components["Y"] != null && components["Z"] != null)
        {
            return new Vector4(components.Value<float>("X"), components.Value<float>("Y"), components.Value<float>("Z"),
                components["W"] == null ? 1f : components.Value<float>("W"));
        }

        throw new JsonSerializationException("The value is not a color.");
    }

    public static string Format(Vector4 color)
    {
        return $"#{ToByte(color.X):X2}{ToByte(color.Y):X2}{ToByte(color.Z):X2}{ToByte(color.W):X2}";
    }

    public static bool TryParse(string text, out Vector4 color)
    {
        color = default;
        var digits = text.AsSpan().Trim().TrimStart('#');
        if (digits.Length is not (6 or 8) || !uint.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var packed))
        {
            return false;
        }

        if (digits.Length == 6)
        {
            packed = (packed << 8) | 0xFF;
        }

        color = new Vector4((packed >> 24) / 255f, ((packed >> 16) & 0xFF) / 255f, ((packed >> 8) & 0xFF) / 255f, (packed & 0xFF) / 255f);
        return true;
    }

    public static Vector4 Quantize(Vector4 color)
    {
        return new Vector4(ToByte(color.X) / 255f, ToByte(color.Y) / 255f, ToByte(color.Z) / 255f, ToByte(color.W) / 255f);
    }

    private static byte ToByte(float component)
    {
        return (byte)MathF.Round(Math.Clamp(component, 0f, 1f) * 255f);
    }
}
