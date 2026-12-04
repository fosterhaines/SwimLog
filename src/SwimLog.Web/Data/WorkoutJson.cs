using System.Text.Json;
using System.Text.Json.Serialization;
using SwimLog.Web.Domain;

namespace SwimLog.Web.Data;

/// <summary>Serialization of a workout's section/set tree to the Sections json column.</summary>
public static class WorkoutJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        // SQL Server's json type does not promise to keep "$kind" as the first property.
        AllowOutOfOrderMetadataProperties = true,
    };

    public static string Serialize(List<WorkoutSection> sections) =>
        JsonSerializer.Serialize(sections, Options);

    public static List<WorkoutSection> Deserialize(string json) =>
        JsonSerializer.Deserialize<List<WorkoutSection>>(json, Options) ?? [];

    /// <summary>A deep copy, so editing the copy can't touch the original.</summary>
    public static List<WorkoutSection> Clone(List<WorkoutSection> sections) =>
        Deserialize(Serialize(sections));
}
