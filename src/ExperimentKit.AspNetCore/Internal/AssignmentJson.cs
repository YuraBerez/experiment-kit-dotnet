using System.Buffers;
using System.Text.Json;

namespace ExperimentKit.AspNetCore;

/// <summary>Writes the wire format of spec R-60. The property order is a contract.</summary>
internal static class AssignmentJson
{
    public static byte[] WriteList(IReadOnlyList<ExperimentAssignment> assignments)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteStartArray("assignments");
            foreach (var assignment in assignments)
            {
                writer.WriteStartObject();
                WriteCommon(writer, assignment);
                writer.WriteString("deduplicationKey", assignment.DeduplicationKey);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return buffer.WrittenSpan.ToArray();
    }

    public static byte[] WriteSingle(ExperimentAssignment assignment)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            WriteCommon(writer, assignment);
            writer.WriteBoolean("inExperiment", assignment.InExperiment);
            writer.WriteString("deduplicationKey", assignment.DeduplicationKey);
            writer.WriteEndObject();
        }

        return buffer.WrittenSpan.ToArray();
    }

    public static string ReasonName(AssignmentReason reason) => reason switch
    {
        AssignmentReason.NotFound => "notFound",
        AssignmentReason.Forced => "forced",
        AssignmentReason.NotRunning => "notRunning",
        AssignmentReason.NotTargeted => "notTargeted",
        AssignmentReason.NotInTraffic => "notInTraffic",
        AssignmentReason.Assigned => "assigned",
        AssignmentReason.Unavailable => "unavailable",
        _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, "Unknown assignment reason."),
    };

    private static void WriteCommon(Utf8JsonWriter writer, ExperimentAssignment assignment)
    {
        writer.WriteString("experiment", assignment.ExperimentKey);
        writer.WriteString("variant", assignment.VariantKey);
        if (assignment.Payload is null)
        {
            writer.WriteNull("payload");
        }
        else
        {
            writer.WritePropertyName("payload");
            writer.WriteRawValue(assignment.Payload);
        }

        writer.WriteString("reason", ReasonName(assignment.Reason));
    }
}
