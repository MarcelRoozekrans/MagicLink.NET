using System.Text.Json.Serialization;

namespace MagicLink.Samples.DeviceFlow;

/// <summary>
/// Source-generated JSON for the server's answers, so no reflection is needed and the tool can be published with Native
/// AOT. The names on the wire are snake_case, such as device_code.
/// </summary>
[JsonSerializable(typeof(Messages.Discovery))]
[JsonSerializable(typeof(Messages.DeviceAuthorization))]
[JsonSerializable(typeof(Messages.TokenResponse))]
[JsonSerializable(typeof(Messages.ErrorResponse))]
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower)]
internal sealed partial class MessagesJson : JsonSerializerContext;
