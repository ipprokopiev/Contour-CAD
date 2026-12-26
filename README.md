# Contour CAD

**Windows x64 · Български / English · 0.9.6**

[Изтегляне за Windows / Download for Windows](https://github.com/ipprokopiev/Contour-CAD/releases/latest) · [Ръководство](Readme-BG.txt) · [Build and tests](Build.txt) · [Components](Components.txt)

Contour CAD е настолно приложение за параметрично 3D моделиране, технически чертежи, сглобки и подготовка за 3D печат. Проектите се съхраняват локално.

![Contour CAD — подготовка на детайли за 3D печат](docs/print.png)

## 3D изглед / 3D viewport

При навигация в тежки модели контурите се скриват временно. Избраните ръбове в 3D редактора остават видими. При спиране се възстановява пълният изглед.

The viewer reuses frozen meshes, the orientation cube and measurement labels. On dense models, decorative edges are suspended during navigation. Surface geometry and exports are unchanged. See [Build and tests](Build.txt) for repeatable viewport checks.

## Интерфейс / Interface

Сменяйте темата и езика от началния прозорец или горната лента. В редактора натиснете **S**, за да търсите команда, после **↑**, **↓** и **Enter** за избор.

Switch between light and dark themes and Bulgarian and English without losing your new project settings. The command search shows available actions for the current workspace. Press **Esc** to close it.

![Contour CAD dark theme](docs/dark.png)

## Начален прозорец / Start window

Изберете работна среда и въведете уникално име за нов проект. Последните 12 проекта се отварят от миниатюрите под формуляра. При празна история там има примери.

Choose a sketch, part, sheet metal, frame or 3D print project. Select a folder and enter a valid, unused name. The file is created immediately. Save later edits with **Ctrl+S** and save a copy with **Ctrl+Shift+S**. Use **Ctrl+N** to return to the start window. The local recent list stores paths, timestamps and previews under the current Windows profile. Right-click a recent entry to forget it without deleting the project.

![Contour CAD start window](docs/start.png)

## Ламарина / Sheet metal

Изберете **Примери → Ламарина · Вентилиран корпус**. В разгъвката влачете сините дръжки за дължината на стените. Използвайте **От скица** за правоъгълна основа с кръгли и правоъгълни отвори.

Open **Examples → Sheet metal · Vented enclosure**. Set individual wall lengths and signed angles, place arrays of holes, slots and rectangular windows on straight panels, then export folded or flat STEP, flat DXF or bend coordinates as CSV. Use 0.9.3 or later to edit these projects.

![Sheet metal flat pattern](docs/sheet-flat.png)

## Изтегляне с влачене / Interactive extrusion

Изберете **Примери → Изтегляне · Две плочи**. Влачете бялата стрелка и изберете **Обединение** или **Изрязване**. Отметките определят кои тела да се променят.

Select a closed sketch profile and press **E**. Drag an axis in the lower left to orient the profile, then drag the white arrow to adjust the signed distance. Face sketches follow the face normal. Choose **New body**, **Join**, **Cut** or **Intersect** and review the affected bodies before applying. Use version 0.9.2 or newer to regenerate multi-target or reoriented extrusions.

![Extrude and cut two plates](docs/extrude.png)

## Първи стъпки

1. Инсталирайте [.NET Desktop Runtime 10 за Windows x64](https://dotnet.microsoft.com/en-us/download/dotnet/10.0), ако липсва.
2. От **Releases** изтеглете пакета с име, завършващо на `-win-x64.zip`. Извлечете цялата папка и отворете `Contour.exe`.
3. Изберете **Примери → 3D печат · Монтажен комплект → 3D ПЕЧАТ**. Записвайте промените си в собствена папка извън програмата.
4. Изберете **↓ Обновления** за проверка на нова версия. При налично издание изберете **Изтегли и инсталирай** и посочете папка. Отворете новото копие чрез **Стартирай**.

## English

Contour CAD is an experimental desktop CAD application with a C# WPF interface and a local Python process using Open CASCADE. Tools include constrained sketches, solid features, assemblies, drawings, sheet metal, frames, CAM simulation and mesh preparation. Open a sample under **Examples** and select **English** in the top bar to switch languages.

Install .NET Desktop Runtime 10 x64. Extract the entire `-win-x64.zip` asset from [Releases](https://github.com/ipprokopiev/Contour-CAD/releases/latest) and run `Contour.exe`. The source archives do not include the Python runtime.

**Updates** checks the latest stable release on demand. The application contacts GitHub without uploading your designs. It checks the asset size, GitHub SHA-256 digest and assembly version before placing a new copy in a separate directory. Launching the new copy is optional. Existing folders and shortcuts stay unchanged. The package is unsigned. The checksum relies on the same GitHub account as the package.

**CAM е само за симулация. Не зареждайте примерния NC файл на машина.** CAM is for software simulation only. Do not run example NC files on equipment. Inspect exported meshes and sliced layers before printing.

## Development

See [build instructions](Build.txt), [release packaging](RELEASING.md) and [third-party notices](Components.txt). The current project extension is `.contour9`. Older examples are included for compatibility tests.
