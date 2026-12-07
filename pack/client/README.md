# pack/client

Сюда складывается содержимое клиента, которое попадёт в `dist/client.zip`.
Папка исключена из git (кроме этого README) — гигабайты в репозиторий не попадут.

Ожидаемая структура:

```
pack/client/
  assets/            звуки, языки, шрифты (assets/indexes/1.7.10.json, assets/objects)
  libraries/         Forge, OptiFine, LWJGL и зависимости (*.jar)
  versions/
    <версия>/
      <версия>.jar   главный jar (приоритет у 1.7.10-Forge.jar)
  natives/           LWJGL 2 dll (lwjgl64.dll, OpenAL64.dll, jinput-*.dll и т.д.)
  mods/              ваши моды
  config/            конфиги модов
  options.txt        опционально: настройки по умолчанию
```

Важно: лаунчер передаёт `-Djava.library.path={client}\natives`, поэтому dll
должны лежать именно в `natives/`, а не внутри папки версии.

После наполнения запустите из корня репозитория:

```powershell
powershell -ExecutionPolicy Bypass -File tools/pack-archives.ps1
```

Скрипт проверит обязательные файлы и соберёт `dist/client.zip` и `dist/jre.zip`.
