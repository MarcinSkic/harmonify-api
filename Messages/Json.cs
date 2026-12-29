using System.Text.Json;
using System.Text.Json.Serialization;

namespace Harmonify.Messages;

public static class Json
{
  /// <summary>
  /// Strict about shape: a missing field or an unexpected null fails, so a record that was read is complete.
  /// </summary>
  public static readonly JsonSerializerOptions Options =
    new()
    {
      PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
      RespectNullableAnnotations = true,
      RespectRequiredConstructorParameters = true,
      Converters =
      {
        new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false)
      }
    };
}
