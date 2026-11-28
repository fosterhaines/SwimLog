namespace SwimLog.Web.Domain;

public enum PoolCourse : byte { SCY, SCM, LCM }

public enum SectionType { WarmUp, PreSet, Drill, Kick, Pull, MainSet, CoolDown, Other }

public enum Activity { Swim, Kick, Pull, Drill }

public enum Stroke { Free, Back, Breast, Fly, IM, Choice }

public enum Effort { Easy, Moderate, Strong, Threshold, Race, Sprint }

public enum EffortPattern { Steady, Descend, Build, NegativeSplit, OddsEvens }

[Flags]
public enum Equipment
{
    None = 0,
    Fins = 1,
    Paddles = 2,
    PullBuoy = 4,
    Snorkel = 8,
    Kickboard = 16,
    Band = 32,
}
