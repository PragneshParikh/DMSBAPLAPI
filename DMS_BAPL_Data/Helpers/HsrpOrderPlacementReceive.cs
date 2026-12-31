// DMS_BAPL_Data\Helpers\HsrpOrderPlacementReceive.cs
// 29.12.2026 Rosmerta HSRP -> BGauss: "5. Order Placement (HSRP)" payload (ERPConnect HSRP APIs, 06-12-2024) received on
// POST api/HSRP/OrderPlacement. The JSON names are exactly Rosmerta's ([JsonPropertyName]); our C# names stay ours.
// Numbers may come as "10" or 10 (Rosmerta's own example sends OrderNumber / FrontPlate as strings, vendorid as a number).
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DMS_BAPL_Data.Helpers
{
    public class HsrpOrderPlacementRequest
    {
        [JsonPropertyName("DealerCode")] public string? DealerCode { get; set; }
        [JsonPropertyName("vendorid"), JsonConverter(typeof(HsrpFlexibleStringConverter))] public string? VendorId { get; set; }
        [JsonPropertyName("OrderNumber"), JsonConverter(typeof(HsrpFlexibleStringConverter))] public string? OrderNo { get; set; }
        [JsonPropertyName("HSRPOrderType")] public string? OrderType { get; set; }
        [JsonPropertyName("OrderDate")] public string? OrderDate { get; set; }
        [JsonPropertyName("ChassisNumber")] public string? ChassisNo { get; set; }
        [JsonPropertyName("EngineNo")] public string? MotorNo { get; set; }
        [JsonPropertyName("RegistrationNo")] public string? RegNo { get; set; }
        [JsonPropertyName("CustomerName")] public string? CustomerName { get; set; }
        [JsonPropertyName("VehicleClass")] public string? VehicleClass { get; set; }
        [JsonPropertyName("VehicleType")] public string? VehicleType { get; set; }
        [JsonPropertyName("Fuel")] public string? Fuel { get; set; }
        [JsonPropertyName("RegDate")] public string? RegDate { get; set; }
        [JsonPropertyName("FrontPlate"), JsonConverter(typeof(HsrpFlexibleStringConverter))] public string? IsFrontPlate { get; set; }
        [JsonPropertyName("RearPlate"), JsonConverter(typeof(HsrpFlexibleStringConverter))] public string? IsRearPlate { get; set; }
        [JsonPropertyName("TLP"), JsonConverter(typeof(HsrpFlexibleStringConverter))] public string? IsTlpsticker { get; set; }
    }

    /// <summary>reply per order, as Rosmerta's own Order Placement reply: [{"STATUS":"1","MESSAGE":"CAF SAVED SUCCESSFULLY"}]</summary>
    public class HsrpOrderPlacementReply
    {
        [JsonPropertyName("STATUS")] public string Status { get; set; } = "0";
        [JsonPropertyName("MESSAGE")] public string Message { get; set; } = "";
    }

    /// <summary>reads a JSON string or number into a string ("10" and 10 -> "10")</summary>
    public class HsrpFlexibleStringConverter : JsonConverter<string?>
    {
        public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            reader.TokenType switch
            {
                JsonTokenType.String => reader.GetString(),
                JsonTokenType.Number => reader.TryGetInt64(out var l) ? l.ToString() : reader.GetDecimal().ToString(System.Globalization.CultureInfo.InvariantCulture),
                JsonTokenType.True => "1",
                JsonTokenType.False => "0",
                JsonTokenType.Null => null,
                _ => throw new JsonException($"Unexpected value for {typeToConvert.Name}")
            };

        public override void Write(Utf8JsonWriter writer, string? value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value);
    }
}
