# pack/jre

Java 8 x64, которая попадёт в `dist/jre.zip`. Папка исключена из git (кроме этого README).

Сейчас здесь распакован **Temurin JRE 8u514-b01 (x64)** — GPLv2 + Classpath Exception.
Содержимое должно лежать в корне: `bin\javaw.exe`, `lib\modules`, `release`, `legal\...`.

Если нужно заменить Java:

1. Скачайте zip c https://adoptium.net/temurin/releases/?version=8 (Windows x64, JRE).
2. Распакуйте так, чтобы `bin\javaw.exe` оказался в `pack/jre/bin/javaw.exe`
   (внутреннюю папку вида `jdk8u...-jre` нужно «поднять»).
3. Пересоберите архив: `powershell -ExecutionPolicy Bypass -File tools/pack-archives.ps1 -SkipClient`.
