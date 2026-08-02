using System.Text.Json;
using System.Text.Json.Serialization;
using VTool.Core.Models;

namespace VTool.Infrastructure.Persistence;

public static class VToolJsonSerializer
{
    public static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = true,
            AllowTrailingCommas = false,
            PropertyNameCaseInsensitive = false,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip,
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        options.Converters.Add(new ProfileIdJsonConverter());
        options.Converters.Add(new ExpressionIdJsonConverter());
        options.Converters.Add(new AssetIdJsonConverter());
        return options;
    }

    private sealed class ProfileIdJsonConverter : JsonConverter<ProfileId>
    {
        public override ProfileId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            ProfileId.Parse(ReadGuidString(ref reader));

        public override void Write(Utf8JsonWriter writer, ProfileId value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value.ToString());
    }

    private sealed class ExpressionIdJsonConverter : JsonConverter<ExpressionId>
    {
        public override ExpressionId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            ExpressionId.Parse(ReadGuidString(ref reader));

        public override void Write(Utf8JsonWriter writer, ExpressionId value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value.ToString());
    }

    private sealed class AssetIdJsonConverter : JsonConverter<AssetId>
    {
        public override AssetId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            AssetId.Parse(ReadGuidString(ref reader));

        public override void Write(Utf8JsonWriter writer, AssetId value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value.ToString());
    }

    private static string ReadGuidString(ref Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException("ID must be a UUID string.");
        }

        return reader.GetString() ?? throw new JsonException("ID must not be null.");
    }
}
