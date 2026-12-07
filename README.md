# Contamination

Минималистичный лаунчер Minecraft 1.7.10 Forge в тёмном «карантинном» стиле на C# / .NET 8 / WPF.

Собирается в один автономный `Contamination.exe` (self-contained, single-file) — .NET у пользователя не требуется. Для установки предусмотрен отдельный `ContaminationSetup.exe`.

Лаунчер разработан специально под нужды сервера Contamination.

## Что умеет

* Две страницы: **ИГРАТЬ** (ник и запуск) и **НАСТРОЙКИ** (память, папка игры, поведение после запуска, ярлык).
* При старте только проверяет `manifest.json`, ничего не скачивая. Кнопка показывает **СКАЧАТЬ**, если клиента нет, **ОБНОВИТЬ**, если вышла новая версия, и **ЗАПУСТИТЬ**, когда всё готово.
* Определяет объём ОЗУ компьютера и по галочке сам подбирает память для Java; ползунок ограничен физическим объёмом памяти.
* Позволяет выбрать папку, где хранятся клиент, Java и версия; при смене папки файлы переносятся с прогрессом.
* После запуска игры может закрыться, скрыться в фон без значка в трее или остаться открытым. Если лаунчер скрыт в фон, после выхода из Minecraft он сам возвращается на экран.
* Пока игра запущена, вкладка «Настройки» и смена ника заблокированы.
* Не требует .NET и не показывает UAC при установке.

## Сборка

```powershell
dotnet publish MyLauncher.csproj -c Release -r win-x64 --self-contained true ^
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true ^
  -p:EnableCompressionInSingleFile=true -o ./publish
```

Результат: `publish/Contamination.exe`.

Установщик (нужен [Inno Setup 6](https://jrsoftware.org/isinfo.php)):

```powershell
powershell -ExecutionPolicy Bypass -File tools/build-installer.ps1
```

Скрипт публикует `publish/Contamination.exe`, собирает установщик и кладёт оба файла в `dist/`:

* `dist/Contamination.exe` — portable-версия;
* `dist/ContaminationSetup.exe` — установщик.

## Установка

Рекомендуемый способ запуска — установка через `ContaminationSetup.exe`. Установщик ставит лаунчер только для текущего пользователя, без прав администратора:

```
%LocalAppData%\Programs\Contamination\Contamination.exe
```

Создаются ярлыки на рабочем столе (можно отключить) и в меню «Пуск», а также деинсталлятор. При удалении лаунчера папки `config` и `game` не стираются. Portable-версия `Contamination.exe` оставлена для локальной проверки и разработки: её можно запускать из любой папки, а ярлык создать в настройках.

## Где хранятся данные

Настройки и адрес манифеста лежат в папке `config` рядом с лаунчером:

* установленная версия — `%LocalAppData%\Programs\Contamination\config`;
* portable — папка `config` рядом с `Contamination.exe`.

```
<папка лаунчера>\config\
  settings.json   ник, ОЗУ, папка игры, поведение после запуска
  manifest.url    необязательный переопределённый URL манифеста
```

При первом запуске новой версии настройки автоматически переносятся из старой `%AppData%\.myserver`. Если в старой папке лежала установленная игра, она остаётся на месте; если игры там нет — папка удаляется.

Игровые файлы по умолчанию лежат рядом с лаунчером, в подпапке `game`:

* установленная версия — `%LocalAppData%\Programs\Contamination\game`;
* portable — папка `game` рядом с `Contamination.exe`.

```
<папка игры>\
  runtime/        Java 8 (bin\javaw.exe)
  client/         клиент Forge (mods, config, libraries, natives, versions, assets)
  cache/          временные архивы
  version.txt     установленная client_version
```

Папку можно изменить в настройках, например на `C:\game\Contamination`. При смене папки `client/`, `runtime/` и `version.txt` переносятся, `cache/` пересоздаётся. Если перенос невозможен, выбранная папка просто будет заполнена заново. Старые установки ничего не теряют: без изменения настройки путь остаётся прежним (если игра уже лежала в `%AppData%\.myserver`, лаунчер продолжит использовать её).

При обновлении клиента удаляются только `mods/`, `config/` и `libraries/`; `options.txt` и `screenshots/` сохраняются.

## Формат manifest.json

```json
{
  "client_version": "v1.7.10-1",
  "client_url": "https://example.com/client.zip",
  "jre_url": "https://example.com/jre8.zip",
  "server_ip": "",
  "server_port": 25565
}
```

* `client_version` — версия сборки клиента (обязательно).
* `client_url` — прямой URL zip-архива клиента (обязательно).
* `jre_url` — прямой URL zip-архива Java 8 (обязателен, если Java ещё не установлена).
* `server_ip` — если пусто, игра запускается в главное меню без автовхода. Поле не показывается в интерфейсе, но поддержка автоподключения сохранена.
* `server_port` — опционально, по умолчанию `25565`.

Поддерживаются только `.zip` (в т.ч. с единственной корневой папкой внутри).

## URL манифеста

По умолчанию используется константа `ManifestUrl` из `Core/AppConfig.cs`:
`https://github.com/kristens1zp-creator/launcher-contamination/releases/latest/download/manifest.json`
(всегда ведёт на манифест последнего релиза).

Переопределить адрес без пересборки можно так:

1. переменная окружения `MYLAUNCHER_MANIFEST_URL`;
2. файл `config\manifest.url` рядом с лаунчером с прямой ссылкой (первая непустая строка).

Если по адресу возвращается веб-страница вместо JSON, лаунчер покажет ошибку и кнопку «Повторить».

## Релизные архивы

Для загрузки в GitHub Releases лаунчеру нужны два zip-архива. Их содержимое
готовится в `pack/` (эта папка исключена из git, кроме README):

```
pack/client/   assets, libraries, versions, natives, mods, config, options.txt
pack/jre/      Java 8 x64 (bin\javaw.exe)
```

Сборка архивов:

```powershell
powershell -ExecutionPolicy Bypass -File tools/pack-archives.ps1
```

Результат — `dist/client.zip` и `dist/jre.zip`, в консоль выводятся размеры и SHA-256.
Скрипт проверяет наличие `javaw.exe`, jar-файлов, `natives` и предупреждает,
если главный jar называется не `1.7.10-Forge.jar` или отсутствуют `assets`.

Чтобы сразу получить черновик манифеста с release-ссылками:

```powershell
powershell -ExecutionPolicy Bypass -File tools/pack-archives.ps1 `
  -Owner kristens1zp-creator -Tag v1.7.10-1
```

`dist/manifest.json` будет ссылаться на
`https://github.com/kristens1zp-creator/launcher-contamination/releases/download/v1.7.10-1/...`.

Сейчас в `pack/jre` распакован **Temurin JRE 8u514-b01 (x64)**; лицензии и
`legal/` включены в архив.

## Запуск игры

* Java: `<папка игры>\runtime\bin\javaw.exe`
* Main class: `net.minecraft.launchwrapper.Launch`
* Tweak class: `cpw.mods.fml.common.launcher.FMLTweaker`
* Classpath: все `.jar` из `client\libraries` (рекурсивно) + главный `.jar` из `client\versions`
* Offline UUID: MD5-UUID v3 от `OfflinePlayer:<ник>`

После успешного старта игры лаунчер закрывается, скрывается в фон без значка в трее или остаётся открытым — в зависимости от настройки. Если лаунчер скрыт в фон, после выхода из Minecraft он сам возвращается на экран без уведомлений, и кнопка запуска снова становится активной. Пока игра работает, настройки и ник заблокированы.
