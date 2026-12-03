using CommunityToolkit.Mvvm.ComponentModel;
using System.ComponentModel;
using System.Globalization;
using System.Reflection;

namespace AvalonPad.Shell.ViewModels;

/// <summary>
/// Как отображать и редактировать свойство в панели «Свойства».
/// </summary>
public enum PropertyEditorKind
{
    /// <summary>
    /// Только чтение (текст): тип сложный, нет сеттера или помечено [ReadOnly(true)].
    /// bool при этом уходит в BooleanReadOnly — флажок виден, но заблокирован.
    /// </summary>
    ReadOnly,

    /// <summary>
    /// Строка или число — однострочный TextBox (коммит при потере фокуса).
    /// </summary>
    Text,

    /// <summary>
    /// bool (в т.ч. bool?) — CheckBox.
    /// </summary>
    Boolean,

    /// <summary>
    /// bool (в т.ч. bool?) без права правки — [ReadOnly(true)], нет сеттера
    /// или вычисляемая строка. Флажок отображается (состояние видно), но
    /// заблокирован (IsEnabled=false) и привязан в Mode=OneWay: править нельзя.
    /// </summary>
    BooleanReadOnly
}

/// <summary>
/// Одно свойство активного документа в панели «Свойства» (Shell, базовый тип
/// без предметных знаний). Обёртка над PropertyInfo: показывает имя, тип и
/// значение, а для правимых свойств даёт редактор. Какие свойства показывать
/// и разрешать к правке, решает сам документ стандартными атрибутами
/// System.ComponentModel: [Browsable(false)] — скрыть, [ReadOnly(true)] —
/// запретить правку, [DisplayName]/[Description] — подпись и подсказка,
/// [Category] — категория (заголовок группы в разметке панели; «пустая»
/// категория — в конец списка без заголовка).
///
/// Второй вариант строки — вычисляемая (конструктор от делегата значения,
/// без PropertyInfo): её добавляют наследники панели для своих предметных
/// строк (счётчики, агрегаты, константы приложения). Всегда «только чтение»,
/// значение пересчитывается при каждом PropertyChanged документа.
///
/// Запись значения — прямая через PropertyInfo: она поднимает
/// PropertyChanged документа, поэтому все виды документа реагируют как на
/// обычное изменение свойства. Некорректный ввод игнорируется, отображение
/// откатывается к фактическому значению.
/// </summary>
public sealed partial class PropertyItemViewModel : ObservableObject
{
    private readonly object? mOwner;
    private readonly PropertyInfo? mProperty;
    private readonly Func<object?>? mValueGetter;

    public PropertyItemViewModel(object owner, PropertyInfo property)
    {
        mOwner = owner;
        mProperty = property;
        mValueGetter = null;

        DisplayName = property.GetCustomAttribute<DisplayNameAttribute>()?.DisplayName ?? property.Name;
        Description = property.GetCustomAttribute<DescriptionAttribute>()?.Description ?? string.Empty;
        Category = property.GetCustomAttribute<CategoryAttribute>()?.Category ?? string.Empty;
        TypeName = FriendlyTypeName(property.PropertyType);
        IsEditable = property.CanWrite && !(property.GetCustomAttribute<ReadOnlyAttribute>()?.IsReadOnly ?? false)
            && IsSimpleEditableType(property.PropertyType);

        Hint = Description.Length == 0
            ? $"{TypeName}"
            : $"{TypeName}{Environment.NewLine}{Description}";

        // Тип значения определяет вид строки даже без права правки:
        // read-only bool показывает заблокированный флажок, а не текст
        // «True»/«False» (как у прочих read-only строк).
        Type underlying = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;

        if (!IsEditable)
        {
            EditorKind = underlying == typeof(bool)
                ? PropertyEditorKind.BooleanReadOnly
                : PropertyEditorKind.ReadOnly;
        }
        else
        {
            EditorKind = underlying == typeof(bool) ? PropertyEditorKind.Boolean : PropertyEditorKind.Text;
        }
    }

    /// <summary>
    /// Вычисляемая строка без привязки к свойству объекта: значение отдаёт
    /// делегат. Для панелей-наследников, добавляющих свои предметные строки
    /// (счётчики, агрегаты, константы) — свойствах документа такие значения
    /// быть не обязаны. Всегда «только чтение»; обновляется вместе с
    /// остальными строками при PropertyChanged документа.
    /// </summary>
    /// <param name="displayName">Подпись строки в панели.</param>
    /// <param name="value">Делегат значения (вызывается при каждом обновлении панели).</param>
    /// <param name="typeName">Имя типа значения для подсказки, например «int»;
    /// «bool»/«bool?» дают заблокированный флажок вместо текста.</param>
    /// <param name="category">Категория строки (как [Category] у свойств);
    /// по умолчанию пустая — «пустая» категория: в конец списка, без заголовка.</param>
    public PropertyItemViewModel(string displayName, Func<object?> value, string typeName, string category = "")
    {
        mOwner = null;
        mProperty = null;
        mValueGetter = value;

        DisplayName = displayName;
        Description = string.Empty;
        TypeName = typeName;
        Category = category ?? string.Empty;
        IsEditable = false;
        Hint = typeName;

        // Вычисляемая строка всегда без права правки; bool по соглашению
        // typeName показывает заблокированный флажок, как read-only bool
        // строк отражения.
        EditorKind = typeName == "bool" || typeName == "bool?"
            ? PropertyEditorKind.BooleanReadOnly
            : PropertyEditorKind.ReadOnly;
    }

    /// <summary>Имя свойства (или [DisplayName]).</summary>
    public string DisplayName { get; }

    /// <summary>Описание из [Description] (пусто, если не задано).</summary>
    public string Description { get; }

    /// <summary>
    /// Категория из [Category]; без атрибута — пустая строка («пустая»
    /// категория). Панель строит по ней группы: именованные категории —
    /// заголовки в разметке (GroupStyle), «пустая» уходит в конец списка
    /// без заголовка. Порядок групп и строк внутри групп задаёт сортировка
    /// строк в PropertiesToolboxViewModel.BuildPropertyRows.
    /// </summary>
    public string Category { get; }

    /// <summary>Подсказка: тип свойства и [Description], если задан.</summary>
    public string Hint { get; }

    /// <summary>Короткое имя типа значения.</summary>
    public string TypeName { get; }

    /// <summary>Можно ли редактировать значение в панели.</summary>
    public bool IsEditable { get; }

    /// <summary>Какой редактор использовать для этого свойства.</summary>
    public PropertyEditorKind EditorKind { get; }

    /// <summary>Фактическое значение свойства (для отображения «только чтение»).</summary>
    public object? Value
    {
        get
        {
            try
            {
                return mProperty is not null ? mProperty.GetValue(mOwner) : mValueGetter!();
            }
            catch (Exception)
            {
                return "(ошибка чтения)";
            }
        }
    }

    /// <summary>Значение для текстового редактора (строки и числа).</summary>
    public string StringValue
    {
        get => Value?.ToString() ?? string.Empty;
        set
        {
            if (TryWrite(value))
                return;

            // Запись не прошла (некорректный ввод или запрет) — откатываем
            // отображение к фактическому значению свойства.
            OnPropertyChanged(nameof(StringValue));
        }
    }

    /// <summary>Значение для флажка (bool и bool?).</summary>
    public bool? BoolValue
    {
        get => Value as bool?;
        set
        {
            if (value is null)
                return;

            if (!TryWrite(value.Value))
                OnPropertyChanged(nameof(BoolValue));
        }
    }

    /// <summary>Перечитать значение (вызывается панелью при PropertyChanged документа).</summary>
    public void Refresh()
    {
        OnPropertyChanged(nameof(Value));
        OnPropertyChanged(nameof(StringValue));
        OnPropertyChanged(nameof(BoolValue));
    }

    private bool TryWrite(object? raw)
    {
        // Вычисляемая строка (mProperty == null) не правится по определению
        if (!IsEditable || mProperty is null)
            return false;

        try
        {
            Type target = Nullable.GetUnderlyingType(mProperty.PropertyType) ?? mProperty.PropertyType;
            object? converted = target == typeof(string)
                ? raw
                : Convert.ChangeType(raw, target, CultureInfo.CurrentCulture);

            mProperty.SetValue(mOwner, converted);
            Refresh();
            return true;
        }
        catch (Exception)
        {
            // FormatException/OverflowException/InvalidCastException/запрет записи —
            // значение не меняется, панель показывает прежнее.
            return false;
        }
    }

    private static bool IsSimpleEditableType(Type type)
    {
        Type underlying = Nullable.GetUnderlyingType(type) ?? type;
        return underlying == typeof(string)
            || (underlying.IsPrimitive && underlying != typeof(char))
            || underlying == typeof(decimal);
    }

    private static string FriendlyTypeName(Type type)
    {
        Type underlying = Nullable.GetUnderlyingType(type) ?? type;
        string name = underlying == typeof(string) ? "string"
            : underlying == typeof(bool) ? "bool"
            : underlying == typeof(int) ? "int"
            : underlying == typeof(long) ? "long"
            : underlying == typeof(double) ? "double"
            : underlying == typeof(decimal) ? "decimal"
            : underlying.Name;

        return underlying != type ? $"{name}?" : name;
    }
}
