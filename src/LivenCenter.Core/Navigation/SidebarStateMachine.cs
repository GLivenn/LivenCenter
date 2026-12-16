namespace LivenCenter.Core.Navigation;

/// <summary>
/// Manages main sidebar auto-collapse when entering a module and conditional restoration when returning to main menu.
/// - If main sidebar is expanded when entering a module, it collapses automatically and remembers to restore on exit.
/// - If main sidebar was already collapsed, or if the user manually toggles the sidebar while inside a module,
///   auto-restore is cancelled so returning to Home never overrides the user's chosen state.
/// </summary>
public sealed class SidebarStateMachine
{
    private bool _inModule;
    private bool _restoreExpandedOnLeave;

    public bool IsExpanded { get; private set; }

    public SidebarStateMachine(bool initialExpanded = false)
    {
        IsExpanded = initialExpanded;
    }

    public bool ToggleManual()
    {
        _restoreExpandedOnLeave = false;
        IsExpanded = !IsExpanded;
        return IsExpanded;
    }

    public void SetManual(bool expanded)
    {
        _restoreExpandedOnLeave = false;
        IsExpanded = expanded;
    }

    public void OnEnterModule()
    {
        if (!_inModule)
        {
            _inModule = true;
            if (IsExpanded)
            {
                _restoreExpandedOnLeave = true;
                IsExpanded = false;
            }
            else
            {
                _restoreExpandedOnLeave = false;
            }
        }
        else if (IsExpanded)
        {
            IsExpanded = false;
        }
    }

    public void OnLeaveModule()
    {
        if (!_inModule)
            return;

        _inModule = false;
        if (_restoreExpandedOnLeave)
        {
            IsExpanded = true;
            _restoreExpandedOnLeave = false;
        }
    }
}
