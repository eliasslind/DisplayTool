namespace DisplayTool.Services;

/// <summary>
/// One place that puts the screen back to normal. Called on normal exit, on crashes,
/// on Windows sign-out and by the panic hotkey. Safe to call more than once.
/// </summary>
public static class SafetyNet
{
    private static readonly List<Action> RestoreActions = new();

    public static void Register(Action restore)
    {
        lock (RestoreActions) RestoreActions.Add(restore);
    }

    public static void RestoreAll()
    {
        Action[] actions;
        lock (RestoreActions) actions = RestoreActions.ToArray();
        foreach (var action in actions)
        {
            try { action(); }
            catch { /* keep going: restoring the rest matters more */ }
        }
    }
}
