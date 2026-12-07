# launcher-contamination

Минималистичный лаунчер Minecraft 1.7.10 Forge на C# / .NET 8 / WPF.

Собирается в один автономный `.exe` (self-contained, single-file), .NET у пользователя не требуется.

## Сборка

```powershell
dotnet publish -c Release -r win-x64 --self-contained true ^
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o ./publish
```

Результат: `publish/MyLauncher.exe`.

## Как это работает

Все данные хранятся в `%AppData%\.myserver`:

```
.myserver/
  runtime/        Java 8 (bin\javaw.exe)
  client/         клиент Forge (mods, config, libraries, natives, versions, assets)
  cache/          временные архивы
  version.txt     установленная client_version
  settings.json   ник и объём ОЗУ
```

При запуске лаунчер скачивает `manifest.json`, сравнивает `client_version` с `version.txt`,
при необходимости обновляет Java и клиент, затем позволяет запустить игру.

При обновлении клиента удаляются только `mods/`, `config/` и `libraries/`;
`options.txt` и `screenshots/` сохраняются.

## Формат manifest.json

```json
{
  "client_version": "1.7.10-1",
  "client_url": "https://example.com/client.zip",
  "jre_url": "https://example.com/jre8.zip",
  "server_ip": "play.example.com",
  "server_port": 25565
}
```

* `client_version` — версия сборки клиента (обязательно).
* `client_url` — прямой URL zip-архива клиента (обязательно).
* `jre_url` — прямой URL zip-архива Java 8 (обязателен, если Java ещё не установлена).
* `server_ip` — если пусто, игра запускается в главное меню без автовхода.
* `server_port` — опционально, по умолчанию `25565`.

Поддерживаются только `.zip` (в т.ч. с единственной корневой папкой внутри).

## URL манифеста

По умолчанию используется константа из `Core/AppConfig.cs` (`https://github.com`).
Переопределить адрес без пересборки можно так:

1. переменная окружения `MYLAUNCHER_MANIFEST_URL`;
2. файл `%AppData%\.myserver\manifest.url` с прямой ссылкой (первая непустая строка).

Если по адресу возвращается веб-страница вместо JSON, лаунчер покажет ошибку и кнопку «Повторить».

## Запуск игры

* Java: `%AppData%\.myserver\runtime\bin\javaw.exe`
* Main class: `net.minecraft.launchwrapper.Launch`
* Tweak class: `cpw.mods.fml.common.launcher.FMLTweaker`
* Classpath: все `.jar` из `client\libraries` (рекурсивно) + главный `.jar` из `client\versions`
* Offline UUID: MD5-UUID v3 от `OfflinePlayer:<ник>`

После успешного старта игры лаунчер закрывается автоматически.
