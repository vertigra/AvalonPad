using AvalonDock.Layout;
using AvalonPad.Core.AvalonDock.Services;
using AvalonPad.Core.AvalonDock.ViewModels;
using AvalonPad.Core.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Reflection;

namespace AvalonPad.Shell.ViewModels;

/// <summary>
/// Панель «Свойства» — закрепляется справа. Базовый тип Shell без предметных
/// знаний: показывает публичные свойства «простых» типов активного документа
/// (редактор, браузер, настройки — любой наследник AvalonDocumentViewModel)
/// и разрешает править те из них, что документ явно разрешил (не помечены
/// [ReadOnly(true)], тип — строка/число/bool). Следит за ActiveDocument
/// через IDockWindowService; значения обновляются при каждом PropertyChanged
/// активного документа.
///
/// Точка расширения для приложений — наследник: переопределяет
/// BuildPropertyRows, вызывает базу и добавляет поверх строки отражения
/// свои предметные строки (константы, вычисляемые значения — см.
/// PropertyItemViewModel(имя, делегат, тип)). Пример —
/// AdamPadPropertiesToolboxViewModel.
///
/// Категории ([Category]) — визуальная группировка: разметка строит по
/// PropertyItemViewModel.Category группы с заголовками (GroupStyle);
/// порядок групп и строк задаёт сортировка в BuildPropertyRows —
/// именованные категории по алфавиту сверху, «пустая» (без [Category]) —
/// в конец без заголовка.
///
/// Разметка — отдельный уровень расширения: (1) слот ExtensionContent —
/// наследник VM подставляет туда свою VM, базовый вид показывает её под
/// таблицей через DataTemplate приложения; (2) полное переопределение вида —
/// свой UserControl приложения + DataTemplate по типу наследника VM.
/// </summary>
public partial class BasePropertiesToolboxViewModel : BaseToolboxViewModel
{
    private readonly IDockWindowService mDockWindowService;
    private AvalonDocumentViewModel? mTrackedDocument;

    public BasePropertiesToolboxViewModel(IDockWindowService dockWindowService): base("Свойства", nameof(BasePropertiesToolboxViewModel))
    {
        mDockWindowService = dockWindowService;
        PreferredSide = AnchorSide.Right;

        mDockWindowService.PropertyChanged += OnDockPropertyChanged;
        Rebuild(mDockWindowService.ActiveDocument);
    }

    /// <summary>
    /// Свойства активного документа (строки таблицы панели).
    /// </summary>
    public ObservableCollection<PropertyItemViewModel> Properties { get; } = [];

    [ObservableProperty]
    public partial string SelectedObjectName { get; set; } = "(нет активного документа)";

    [ObservableProperty]
    public partial bool HasDocument { get; private set; }

    /// <summary>
    /// Слот дополнения разметки: наследник панели подставляет сюда свою VM
    /// (или любой контент) — базовый вид показывает его под таблицей свойств,
    /// рендер через DataTemplate приложения по типу объекта. Пустой слот
    /// не занимает места (ContentPresenter с null-контентом рисует ноль).
    /// Так приложение «дополняет» разметку панели, не наследуя
    /// сам вид (пример — DocumentStatsViewModel в AdamPad).
    /// </summary>
    [ObservableProperty]
    public partial object? ExtensionContent { get; set; }

    private void OnDockPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IDockWindowService.ActiveDocument))
            Rebuild(mDockWindowService.ActiveDocument);
    }

    private void Rebuild(AvalonDocumentViewModel? document)
    {
        if (ReferenceEquals(mTrackedDocument, document))
            return;

        mTrackedDocument?.PropertyChanged -= OnDocumentPropertyChanged;
        mTrackedDocument = document;

        Properties.Clear();

        if (document is null)
        {
            SelectedObjectName = "(нет активного документа)";
            HasDocument = false;
            return;
        }

        SelectedObjectName = document.Title;
        HasDocument = true;

        BuildPropertyRows(document);

        document.PropertyChanged += OnDocumentPropertyChanged;
    }

    /// <summary>
    /// Построить строки панели для активного документа. База добавляет строки
    /// отражения по публичным свойствам документа; наследник приложения может
    /// переопределить метод, вызвать базу и добавить свои предметные строки
    /// через Properties.Add — они обновляются вместе с остальными при каждом
    /// PropertyChanged документа.
    ///
    /// Порядок строк задаёт и порядок категорий в панели: именованные
    /// ([Category]) — по алфавиту сверху, «пустая» категория — в конец без
    /// заголовка; сами заголовки рисует разметка (GroupStyle по Category).
    /// </summary>
    protected virtual void BuildPropertyRows(AvalonDocumentViewModel document)
    {
        // Отражение по публичным свойствам: показываем только «простые» типы —
        // сервисы, команды и коллекции в панель не попадают.
        // Какие из них скрывать совсем ([Browsable(false)]) и запрещать к правке
        // ([ReadOnly(true)]) — решает сам документ стандартными атрибутами.

        // Порядок: именованные категории ([Category]) по алфавиту сверху,
        // затем «пустая» категория (без атрибута или с пустой строкой) — в
        // конец; внутри категории — по [DisplayName]/имени. Отсутствие
        // [Category] даёт null-ключ, поэтому ранг (0 — именованная,
        // 1 — «пустая») ставится отдельным ключом, а не порядком строк.
        static string? CategoryName(PropertyInfo property) =>
            property.GetCustomAttribute<CategoryAttribute>()?.Category is { Length: > 0 } name ? name : null;

        var items = document.GetType()
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(IsDisplayable)
            .OrderBy(p => CategoryName(p) is null ? 1 : 0)
            .ThenBy(CategoryName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(p => p.GetCustomAttribute<DisplayNameAttribute>()?.DisplayName ?? p.Name, StringComparer.OrdinalIgnoreCase);

        foreach (PropertyInfo property in items)
            Properties.Add(new PropertyItemViewModel(document, property));
    }

    private static bool IsDisplayable(PropertyInfo property)
    {
        // Индексаторы и свойства без геттера не показываем.
        if (property.GetIndexParameters().Length > 0 || property.GetGetMethod() is null)
            return false;

        // Явно скрытые автором документа.
        if (property.GetCustomAttribute<BrowsableAttribute>() is { Browsable: false })
            return false;

        // «Простые» типы: строки, числа, bool, перечисления, DateTime/TimeSpan/Guid.
        Type underlying = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        return underlying == typeof(string)
            || underlying.IsPrimitive
            || underlying.IsEnum
            || underlying == typeof(decimal)
            || underlying == typeof(DateTime)
            || underlying == typeof(TimeSpan)
            || underlying == typeof(Guid);
    }

    private void OnDocumentPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not AvalonDocumentViewModel document || !ReferenceEquals(document, mTrackedDocument))
            return;

        if (e.PropertyName == nameof(AvalonDocumentViewModel.Title))
            SelectedObjectName = document.Title;

        foreach (PropertyItemViewModel item in Properties)
            item.Refresh();
    }
}
