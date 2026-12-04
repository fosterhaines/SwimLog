using SwimLog.Web.Domain;

namespace SwimLog.Web.Notation;

// The words the parser understands. Add a synonym here, e.g. another way to write an effort.
public static partial class SetShorthand
{
    private static readonly Dictionary<string, SectionType> HeadingWords = new()
    {
        ["warmup"] = SectionType.WarmUp, ["wu"] = SectionType.WarmUp,
        ["preset"] = SectionType.PreSet, ["pre"] = SectionType.PreSet,
        ["mainset"] = SectionType.MainSet, ["main"] = SectionType.MainSet, ["ms"] = SectionType.MainSet,
        ["drill"] = SectionType.Drill, ["drills"] = SectionType.Drill, ["drillset"] = SectionType.Drill,
        ["kick"] = SectionType.Kick, ["kickset"] = SectionType.Kick,
        ["pull"] = SectionType.Pull, ["pullset"] = SectionType.Pull,
        ["cooldown"] = SectionType.CoolDown, ["cd"] = SectionType.CoolDown, ["warmdown"] = SectionType.CoolDown,
        ["other"] = SectionType.Other,
    };

    private static readonly Dictionary<string, Effort> Efforts = new()
    {
        ["easy"] = Effort.Easy, ["ez"] = Effort.Easy, ["recovery"] = Effort.Easy,
        ["moderate"] = Effort.Moderate, ["mod"] = Effort.Moderate, ["medium"] = Effort.Moderate,
        ["strong"] = Effort.Strong,
        ["threshold"] = Effort.Threshold, ["thresh"] = Effort.Threshold,
        ["race"] = Effort.Race, ["race-pace"] = Effort.Race, ["fast"] = Effort.Race,
        ["sprint"] = Effort.Sprint, ["all-out"] = Effort.Sprint,
    };

    private static readonly Dictionary<string, Stroke> Strokes = new()
    {
        ["free"] = Stroke.Free, ["freestyle"] = Stroke.Free, ["fr"] = Stroke.Free,
        ["back"] = Stroke.Back, ["backstroke"] = Stroke.Back, ["bk"] = Stroke.Back,
        ["breast"] = Stroke.Breast, ["breaststroke"] = Stroke.Breast, ["br"] = Stroke.Breast,
        ["fly"] = Stroke.Fly, ["butterfly"] = Stroke.Fly,
        ["im"] = Stroke.IM,
        ["choice"] = Stroke.Choice, ["ch"] = Stroke.Choice,
    };

    private static readonly Dictionary<string, Activity> Activities = new()
    {
        ["swim"] = Activity.Swim, ["kick"] = Activity.Kick, ["pull"] = Activity.Pull, ["drill"] = Activity.Drill,
    };

    private static readonly Dictionary<string, EffortPattern> Patterns = new()
    {
        ["steady"] = EffortPattern.Steady,
        ["descend"] = EffortPattern.Descend, ["desc"] = EffortPattern.Descend,
        ["build"] = EffortPattern.Build,
        ["odds/evens"] = EffortPattern.OddsEvens,
        ["negative-split"] = EffortPattern.NegativeSplit,
    };

    private static readonly Dictionary<string, Equipment> EquipmentWords = new()
    {
        ["fins"] = Equipment.Fins, ["paddles"] = Equipment.Paddles, ["buoy"] = Equipment.PullBuoy,
        ["snorkel"] = Equipment.Snorkel, ["kickboard"] = Equipment.Kickboard, ["board"] = Equipment.Kickboard,
        ["band"] = Equipment.Band,
    };
}
