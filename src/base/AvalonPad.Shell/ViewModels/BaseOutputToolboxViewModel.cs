using AvalonDock.Layout;
using AvalonPad.Core.Services;
using AvalonPad.Core.ViewModels;
using System.Collections.ObjectModel;

namespace AvalonPad.Shell.ViewModels;

/// <summary>
/// Панель «Вывод» — закрепляется снизу, логирует сообщения приложения.
/// </summary>
public sealed partial class BaseOutputToolboxViewModel : BaseToolboxViewModel
{

    #region Services

    private readonly ILogService<BaseOutputToolboxViewModel> mLogService;

    #endregion

    public BaseOutputToolboxViewModel(ILogService<BaseOutputToolboxViewModel> logService) : base("Вывод", nameof(BaseOutputToolboxViewModel))
    {
        mLogService = logService;
        PreferredSide = AnchorSide.Bottom;
    }

    public ObservableCollection<string> LogLines => mLogService.LogLines;
}
