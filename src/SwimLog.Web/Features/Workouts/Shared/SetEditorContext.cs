using SwimLog.Web.Domain;
using SwimLog.Web.Notation;

namespace SwimLog.Web.Features.Workouts.Shared;

/// <summary>
/// Cascaded from <see cref="WorkoutForm"/> to every nested editor. Editors mutate the
/// workout in place and call <see cref="Changed"/> so totals at the top re-render.
/// </summary>
public sealed class SetEditorContext(Workout workout, Action changed)
{
    public Workout Workout => workout;
    public string Unit => Labels.Unit(workout.Course);
    public void Changed() => changed();
}
