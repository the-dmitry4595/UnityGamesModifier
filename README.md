# Unity Games Modifier

**Русский** · [English](README.en.md)

Библиотека для модов на [MelonLoader](https://github.com/LavaGang/MelonLoader). Вызови из своего мода два метода, чтобы заменить музыку в меню и текстуру стены. Через тот же API можно создать объект из Unity AssetBundle и задать его поведение на C#.

UGM меняет ресурсы в памяти игры. Файлы игры остаются без изменений. Самостоятельно библиотека ничего не заменяет. Правила задаёт твой мод или [ExampleMod](ExampleMod/Example.cs).

## Пример мода

Добавь ссылки на `UnityGamesModifier.dll`, MelonLoader и сборки Unity из целевой игры. Положи свои файлы в `UserData\MyMod`. Подставь имена клипа и текстуры из игры.

```csharp
using MelonLoader;
using UnityGamesModifier;

[assembly: MelonInfo(typeof(MyMod), "My Mod", "1.0.0", "YourName")]
[assembly: MelonGame(null, null)]

public sealed class MyMod : MelonMod
{
    public override void OnInitializeMelon()
    {
        Modifier.ReplaceAudio("MenuTheme", @"MyMod\menu.wav");
        Modifier.ReplaceTexture("Wall_Diffuse", @"MyMod\wall.png");
    }
}
```

`MenuTheme` и `Wall_Diffuse` — примеры имён `AudioClip.name` и `Texture2D.name`. Регистр букв не важен. Замена действует на все найденные совпадения. Относительные пути отсчитываются от `UserData`. Можно указать и абсолютный путь, например `@"D:\Mods\menu.wav"`.

## Сборка и установка

1. Установи MelonLoader в целевую игру и запусти её один раз. Для IL2CPP это нужно для генерации сборок.
2. Скопируй [Game.example.props](Game.example.props) в `Game.local.props` рядом с [UnityGamesModifier.sln](UnityGamesModifier.sln). В `GameDir` укажи папку игры, в которой лежит каталог `MelonLoader`. Git игнорирует локальный файл.
3. Для Mono раскомментируй в копии строки `UnityBackend` и `UnityManagedDir`. Проверь имя папки `*_Data`. Для IL2CPP оставь эти строки закомментированными.
4. Открой решение в Visual Studio, выбери **Release** и нажми **Ctrl+Shift+B**. Из терминала в корне проекта можно выполнить ту же сборку.

```powershell
dotnet build UnityGamesModifier.sln -c Release
```

| Целевая игра | Что нужно для сборки | Где искать DLL |
| --- | --- | --- |
| IL2CPP | .NET SDK с поддержкой .NET 6, `MelonLoader\net6` и `MelonLoader\Il2CppAssemblies` | `bin\Release\net6.0` |
| Mono | .NET Framework 4.7.2 Developer Pack, `MelonLoader\net472` и `*_Data\Managed` | `bin\Release\net472` |

Скопируй `UnityGamesModifier.dll` из папки проекта `UnityGamesModifier` и DLL своего мода в `Mods` игры. Для первой проверки подойдёт `ExampleMod.dll` из проекта `ExampleMod`. Используй DLL для одного и того же бэкенда.

<details>
<summary>Сборка из PowerShell без локального файла настроек</summary>

Первая команда предназначена для IL2CPP, вторая — для Mono. Подставь свои пути.

```powershell
dotnet build UnityGamesModifier.sln -c Release "-p:GameDir=D:\Games\MyGame"

dotnet build UnityGamesModifier.sln -c Release -p:UnityBackend=Mono `
  "-p:GameDir=D:\Games\MyGame" "-p:UnityManagedDir=D:\Games\MyGame\MyGame_Data\Managed"
```

В [Unity.props](Unity.props) перечислены ссылки на модули Unity и MelonLoader. Параметр `-p:MelonDir=...` позволяет задать отдельный путь к MelonLoader. Игре нужны модули Audio, AssetBundle, ImageConversion, UnityWebRequest, UnityWebRequestAudio и uGUI. Набор доступных методов зависит от сборки игры.

</details>

## Как узнать имена ресурсов

1. Установи библиотеку и [ExampleMod](ExampleMod/Example.cs). Создай пустой файл `UserData\ExampleMod\dump-names.flag`.
2. Запусти игру и открой нужную сцену. В папке `UserData\ExampleMod` появятся `audio-names.txt` и `texture-names.txt`. В них перечислены ресурсы, загруженные на момент инициализации сцены.
3. Сохрани нужные имена и удали флаг. Пока он существует, пример перезаписывает списки при инициализации каждой сцены.
4. Для проверки замени имена в `Example.cs`, положи `menu.wav` и `wall.png` в `UserData\ExampleMod`, пересобери пример и обнови его DLL в `Mods`. Пример пропускает отсутствующие файлы.

В журнале MelonLoader запись `[UGM] Loaded` означает, что файл загружен. Запись `[UGM] Applied` появляется при первом совпадении. Если видишь только `Loaded`, проверь имя ресурса и открой сцену, где он используется.

## API и ограничения

Вызывай [Modifier](UnityGamesModifier/Modifier.cs) из главного потока Unity. Методы замены регистрируют загрузку, которая завершается в последующих кадрах.

| Вызов | Результат |
| --- | --- |
| `ReplaceAudio(name, path)` | Меняет `AudioSource.clip`. Если трек играет, сохраняет позицию, когда она укладывается в длину нового клипа. |
| `ReplaceTexture(name, path, linear: false)` | Меняет текстуры материалов, `RawImage`, `Image.sprite` и `SpriteRenderer.sprite`. Для карт данных передай `linear: true`. |
| `RemoveAudio(name)` и `RemoveTexture(name)` | Отменяют загрузку и возвращают исходные ссылки, если игра ещё не назначила другой ресурс. Возвращают `false`, когда правила и ожидающей загрузки нет. |
| `GetLoadedAudioNames()` и `GetLoadedTextureNames()` | Возвращают отсортированные массивы имён без повторений. |
| `Refresh()` | Ставит в очередь поиск новых объектов. Файлы с диска при этом повторно не читаются. |
| `RescanInterval` | Задаёт интервал поиска в секундах. По умолчанию `5f`. Значение `0f` отключает периодический поиск. |

**Звук.** Для первого запуска используй WAV PCM 8, 16, 24 или 32 бита либо WAV IEEE float 32 бита. Для MP3 и OGG необходим рабочий `DownloadHandlerAudioClip`. В некоторых IL2CPP-играх этот код отсутствует. Отдельные вызовы `PlayOneShot`, FMOD Studio и Wwise не перехватываются.

**Текстуры.** Поддерживаются PNG и JPEG. Настройки фильтрации и повторения берутся из первой совпавшей текстуры. Для спрайтов сохрани пропорции оригинала. Библиотека создаёт прямоугольную сетку и пропускает упакованные спрайты. `Image.overrideSprite` и индивидуальные `MaterialPropertyBlock` не обрабатываются.

**Повторная замена.** Если файл изменился, снова вызови `ReplaceAudio` или `ReplaceTexture`. Для каждого имени в пределах одного типа действует одно общее правило. Последняя успешная загрузка заменяет предыдущую. Удаление правила не возвращает замену другого мода.

**Ошибки.** Неверный путь, неподдерживаемое расширение или пустое имя вызывают исключение при регистрации. Ошибки декодирования попадают в журнал. Предыдущая рабочая замена сохраняется.

## 3D-модель и её поведение

1. Импортируй модель в Unity, настрой материалы, масштаб и коллайдеры, затем сохрани префаб. Подбери версию Unity, платформу и графический конвейер под игру.
2. Скопируй [ExportModifierPrefab.cs](UnityEditor/ExportModifierPrefab.cs) в `Assets/Editor` проекта Unity. Выбери префаб в окне Project и нажми **Assets → Unity Games Modifier → Export prefab**. Укажи отдельную папку вывода. Экспорт использует активную платформу сборки.
3. Помести полученный `robot.bundle` в `UserData\MyMod`. Скопируй внутренний путь префаба из Unity Console.
4. Добавь `using UnityEngine;` в начало файла мода и вставь следующий код внутрь класса `MyMod`. Замени имя сцены, путь префаба и мировые координаты.

```csharp
private GameObject robot;

public override void OnSceneWasInitialized(int buildIndex, string sceneName)
{
    if (sceneName != "MainMenu" || robot) return;

    robot = Modifier.SpawnModel(
        @"MyMod\robot.bundle",
        "assets/models/robot.prefab",
        new Vector3(0f, 1f, 3f),
        Quaternion.identity,
        (obj, dt) => obj.transform.Rotate(0f, 45f * dt, 0f));
}
```

`SpawnModel` синхронно загружает префаб, возвращает экземпляр `GameObject` и повторно использует открытый бандл. Последний аргумент необязателен. Здесь он поворачивает объект на 45 градусов в секунду, пока объект активен. Если функция выдаёт исключение, мод отключает её для этого экземпляра и записывает ошибку. Для удаления вызови `UnityEngine.Object.Destroy(robot)`.

Логика находится в коде мода. Форматы `.fbx`, `.obj` и `.blend` нужно предварительно импортировать в Unity. Изменения локальны и не синхронизируются с другими игроками.

## Проверка

```powershell
dotnet run --project Tests\UnityGamesModifier.Tests.csproj -c Release
```

Тесты проверяют декодер WAV и управляемую часть мода на имитациях объектов Unity. Воспроизведение звука, отрисовку текстур и загрузку реальных AssetBundle нужно проверять в целевой игре.
