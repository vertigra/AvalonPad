# Атрибуты `[ReadOnly(true)]` и родственные в AvalonPad

Дока по семейству атрибутов `System.ComponentModel`, которые читает панель «Свойства», и по тому, **чего от них ожидать за пределами панели**.

## 1. Главное: атрибут — это только метаданные

Атрибуты сами по себе ничего не делают. `[ReadOnly(true)]` не запрещает присваивание, не блокирует привязку и не влияет на сериализацию — это просто запись в метаданных типа. Эффект появляется только у того кода, который эти метаданные **читает**:

| Потребитель | Читает ли `[ReadOnly(true)]` |
|---|---|
| Панель «Свойства» AvalonPad (`PropertyItemViewModel`) | **Да** — переводит строку в режим «только чтение» |
| WPF DataGrid (автоколонки) | Да, через `PropertyDescriptor.IsReadOnly` |
| WinForms `PropertyGrid` | Да |
| Обычная WPF-привязка к CLR-свойству VM | **Нет** |
| Сериализаторы (System.Text.Json, XmlSerializer) | Нет |
| Компилятор C# | Нет — присвоить значение можно всегда |

Поэтому правило: атрибут — это **заявление для инструментов**, а настоящая защита неизменности делается на уровне самого свойства (сеттера).

## 2. Контракт панели «Свойства» в AvalonPad

Панель (`PropertiesToolboxViewModel` + `PropertyItemViewModel` в AvalonPad.Shell) строит строки отражением по публичным свойствам активного документа (наследника `AvalonDocumentViewModel`). Что она читает:

| Атрибут | Эффект в панели |
|---|---|
| `[Browsable(false)]` | Строка **не показывается вообще** |
| `[ReadOnly(true)]` | Строка показывается **без права правки**: bool — заблокированный флажок (`EditorKind = BooleanReadOnly`), остальные типы — текст (`EditorKind = ReadOnly`) |
| `[DisplayName("Заголовок")]` | Подпись строки (без атрибута — имя свойства) |
| `[Description("...")]` | Текст подсказки (тип + описание) |
| `[Category("Состояние")]` | Заголовок группы (группировка рисуется в разметке, п. 4); внутри группы — по `[DisplayName]`/имени. Без атрибута — «пустая» категория: без заголовка, в конец списка |

**Какие свойства попадают в панель** (`IsDisplayable`): публичные, с геттером, не индексаторы, тип «простой» — `string`, примитивы, перечисления, `decimal`, `DateTime`, `TimeSpan`, `Guid` (включая `Nullable<>`-варианты). Сервисы, команды, коллекции в панель не попадают.

**Правило редактируемости** (`IsEditable` в `PropertyItemViewModel`):

```csharp
IsEditable = property.CanWrite                                            // есть публичный сеттер
    && !(property.GetCustomAttribute<ReadOnlyAttribute>()?.IsReadOnly ?? false) // нет [ReadOnly(true)]
    && IsSimpleEditableType(property.PropertyType);                       // string или число (bool → CheckBox)
```

Практические следствия:

- **enum показывается, но правиться не может** — тип не входит в `IsSimpleEditableType`, строка уходит в ReadOnly;
- **read-only bool показывает заблокированный флажок** (`BooleanReadOnly`) — запрет касается правки, а не отображения: состояние видно с первого взгляда;
- **свойство без сеттера** — автоматически read-only, атрибут можно не ставить;
- запись значения идёт через `PropertyInfo.SetValue` + `Convert.ChangeType` с `CurrentCulture` — некорректный ввод просто откатывает отображение к фактическому значению.

## 3. `[ReadOnly(true)]` — подробно

Определение из исходников .NET (System.ComponentModel.Primitives):

```csharp
[AttributeUsage(AttributeTargets.All)]
public sealed class ReadOnlyAttribute : Attribute
{
    public static readonly ReadOnlyAttribute Yes    = new ReadOnlyAttribute(true);
    public static readonly ReadOnlyAttribute No     = new ReadOnlyAttribute(false);
    public static readonly ReadOnlyAttribute Default = No;

    public ReadOnlyAttribute(bool isReadOnly) => IsReadOnly = isReadOnly;
}
```

- Параметрless-конструктора **нет** — пишите всегда `[ReadOnly(true)]` или `[ReadOnly(false)]` явно.
- `[ReadOnly(true)]` и `[ReadOnly(false)]` — **разные** экземпляры; отсутствие атрибута эквивалентно `[ReadOnly(false)]` (`Default`).
- Ставится на всё (`AttributeTargets.All`), но в AvalonPad его смысл имеет только **на свойстве**.

### Чего `[ReadOnly(true)]` НЕ делает

1. **Не запрещает запись из кода.** `doc.IsModified = true;` компилируется и работает — так и задумано: панель запрещает правку *пользователю*, а оболочка (`IDockWindowService`, адаптер браузера) меняет эти свойства свободно.
2. **Не влияет на обычные привязки WPF.** Binding к CLR-свойству с публичным сеттером будет писать в него в режиме TwoWay независимо от атрибута. Атрибут читается WPF только в PropertyDescriptor-пути (источники-`DependencyObject`, `ItemProperties`) — в исходниках WPF это видно буквально: `DependencyObjectPropertyDescriptor` проверяет `Attributes.Contains(ReadOnlyAttribute.Yes)`, но обычный путь к plain-VM идёт мимо.
3. **Не виден с уровня класса.** `[ReadOnly(true)]` на *классе* документа панель не заметит: она спрашивает атрибут у `PropertyInfo`, а наследование атрибутов распространяется на базовые *типы*, не на сам объект-владелец. Маркировать нужно каждое свойство.

### Сочетание с `[ObservableProperty]`

В репозитории стандартный паттерн — атрибуты на partial-свойстве (CommunityToolkit.Mvvm 8.4.2, C# partial properties):

```csharp
[ObservableProperty]
[ReadOnly(true)]
public partial string ContentId { get; set; } = $"doc-{Guid.NewGuid()}";   // AvalonDocumentViewModel

[ReadOnly(true)]
[ObservableProperty]
[NotifyCanExecuteChangedFor(nameof(StopCommand))]
public partial bool IsLoading { get; set; }                                // BrowserDocumentViewModel
```

Порядок атрибутов не важен. Атрибут остаётся на свойстве, отражение его видит. Сеттер обязан быть публичным в объявлении — ограничить его можно, но см. ниже.

## 4. Остальные атрибуты семейства

**Поддержаны панелью (пять из раздела 2) и ещё встречаются в экосистеме:**

- **`[Browsable(bool)]`** — `[AttributeUsage(AttributeTargets.All)]`, sealed. `false` = «скрыть из инструментов редактирования». В панели — полное скрытие строки. Типовое применение — «технические» свойства, дублирующие другие (`AddressText` в `BrowserDocumentViewModel`, `Content` в `EditorTabViewModel`).
- **`[DisplayName(string)]`** — человекочитаемое имя. В панели — подпись строки и вторичный ключ сортировки. Без него — имя свойства как есть.
- **`[Description(string)]`** — описание. В панели — подсказка (`TypeName` + описание). Стоит писать её у каждого правимого свойства.
- **`[Category(string)]`** — категория. В панели — визуальная группировка: разметка (GroupStyle + CollectionViewSource по `PropertyItemViewModel.Category`) рисует заголовок категории, строки одной категории идут под ним. Порядок задаёт панель (`BuildPropertyRows`): именованные категории — по алфавиту сверху, «пустая» (без атрибута или пустая строка) — в конец списка без заголовка — поднимайте нужное наверх явным `[Category]`. Вычисляемая строка (`PropertyItemViewModel(имя, делегат, тип)`) принимает категорию необязательным параметром `category`.
- **`[DefaultValue(...)]`** — семантическое значение по умолчанию (AttributeTargets.All, 15+ конструкторов). AvalonPad **не читает**; используется PropertyGrid'ами WinForms/Xceed для «сброса» и выделения изменённых значений, Newtonsoft.Json с `DefaultValueHandling.Ignore`. На поведение `[ObservableProperty]` не влияет — инициализатор `= ...` остаётся единственным источником значения.
- **`[TypeConverter(typeof(...))]`**, **`[Editor(typeof(...), typeof(...))]`** — подсказки дизайнеру/PropertyGrid, какой конвертер/редактор использовать для значения. Панель их не читает (редактор выбирается по типу: `Text`/`Boolean`/`ReadOnly`/`BooleanReadOnly`).
- **`[EditorBrowsable(EditorBrowsableState.Never)]`** — прячет член из IntelliSense для *потребителей кода* (на API-библиотеки). На панель не влияет.
- **`[Bindable(true)]`**, `[DesignOnly]`, `[Localizable]`, `[RefreshProperties]` — дизайн-тайм атрибуты студии/WinForms; в AvalonPad смысла не имеют.

**Не путать с другой семьёй — `System.ComponentModel.DataAnnotations`:** `[Display(Name=..., Description=..., GroupName=...)`, `[Editable(false)]`, `[Required]`, `[Range]`, `[StringLength]`. Это атрибуты валидации и ASP.NET/EF-инфраструктуры. AvalonPad их не читает: `[Editable(false)]` на строку панели не действует (и DataGrid автоколонки его игнорируют — это видно по исходникам `DataGridColumn.CreateDefaultColumn`, который проверяет только `PropertyDescriptor.IsReadOnly`). В проекте, где валидация подключается через `ObservableValidator`, они пригодятся отдельно — но с текущей панелью «работающий» вариант именно `System.ComponentModel`.

## 5. Экосистема: кто что уважает

| Атрибут | Панель AvalonPad | WPF DataGrid (автоколонки) | WinForms PropertyGrid | Обычные WPF-привязки |
|---|---|---|---|---|
| `[ReadOnly(true)]` | read-only строка | read-only колонка, `Mode=OneWay` | read-only строка | игнорируют |
| `[Browsable(false)]` | скрыта | не влияет (колонка всё равно создаётся) | скрыта | игнорируют |
| `[DisplayName]` | подпись | заголовок колонки остаётся именем свойства | подпись | игнорируют |
| `[Description]` | подсказка | не влияет | подсказка | игнорируют |
| `[Category]` | группировка (заголовок) | не влияет | группировка | игнорируют |
| `[DefaultValue]` | не читает | не влияет | сброс значения | игнорируют |

Проверено по исходникам WPF (`DataGridColumn.CreateDefaultColumn`): колонка делается read-only, когда `PropertyDescriptor.IsReadOnly == true`, т.е. когда у свойства **нет сеттера или стоит `[ReadOnly(true)]`** — атрибут там работает именно через PropertyDescriptor.

## 6. «Read-only» по-настоящему: уровни защиты

Атрибут управляет только панелью. Если свойство должно быть неизменяемым *фактически*, выбирайте уровень:

**1. `[ReadOnly(true)]` + публичный сеттер** — то, что сейчас в репе (`Title`, `ToolTip`, `StartUrl`, `CurrentUrl`, `CanGoForward`, `IsLoading`, `FilePath`...). Правильно, когда свойство меняет оболочка/вид программно, а запрет нужен только для ручной правки в панели.

**2. `private set` + `[ObservableProperty]`** — снаружи никто не запишет, PropertyChanged продолжает работать. Уже используется:

```csharp
[ObservableProperty]
public partial bool HasDocument { get; private set; }   // PropertiesToolboxViewModel
```

**3. Get-only свойство** — вычисляемое значение; привязывать только в `Mode=OneWay` (TwoWay/OneWayToSource на свойстве без сеттера писать не может):

```csharp
public string DisplayName => property.GetCustomAttribute<DisplayNameAttribute>()?.DisplayName ?? property.Name;
```

**4. Вето в хуке генератора** — `partial void OnXChanging(T value)` вызывается *до* присваивания; выброс исключения отменит изменение:

```csharp
[ObservableProperty]
public partial bool IsModified { get; set; }
partial void OnIsModifiedChanging(bool value) { /* throw, если менять нельзя */ }
```

## 7. Шаблон: документ с правильными атрибутами

```csharp
public partial class ExampleDocumentViewModel : AvalonDocumentViewModel
{
    // Правится пользователем через панель
    [Category("Основное")]
    [DisplayName("Имя файла")]
    [Description("Имя открытого файла без пути")]
    [ObservableProperty]
    public partial string FileName { get; set; } = string.Empty;

    // Показывается, но правится только приложением
    [Category("Состояние")]
    [ReadOnly(true)]
    [ObservableProperty]
    public partial string FullPath { get; set; } = string.Empty;

    // В панель не показывать вовсе — дублирует FileName
    [Browsable(false)]
    [ObservableProperty]
    public partial string InternalCacheKey { get; set; } = string.Empty;

    // Снаружи неизменяемо, меняет только вид
    [Category("Состояние")]
    [ReadOnly(true)]
    [ObservableProperty]
    public partial bool IsBusy { get; private set; }
}
```

## 8. Шпаргалка

- `[ReadOnly(true)]` — запрет правки **в панели**; свойство остаётся свободно меняющимся из кода и из привязок.
- `[Browsable(false)]` — убрать строку из панели совсем.
- `[DisplayName]` + `[Description]` — подпись и подсказка; `[Category]` — группировка (заголовок категории; «пустая» категория — в конец без заголовка). Ставьте у всех видимых свойств.
- Настоящая неизменяемость — `private set` или get-only; атрибут защиты не даёт.
- Атрибут ставится на **каждое** свойство (на класс — бесполезно для панели).
- DataAnnotations (`[Editable]`, `[Display]`) — другая семья, панель их не читает.

---

*Все положения про атрибуты сверены с исходниками dotnet/runtime и dotnet/wpf, а контракт панели — с реальным кодом `PropertyItemViewModel` / `PropertiesToolboxViewModel` AvalonPad.*
