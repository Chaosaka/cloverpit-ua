# Встановлення української без запуску інсталятора

Ця збірка призначена для Windows і Steam-збірки CloverPit **22785177**. Потрібен Python 3.10 або новіший.

1. Закрийте CloverPit. Якщо вже стоїть попередній українізатор, відновіть оригінальні файли через його інсталятор або перевірку цілісності в Steam.
2. Розпакуйте архів і відкрийте PowerShell у розпакованій папці. Підставте свій шлях до папки з `CloverPit.exe`.

   ~~~powershell
   python .\Prepare-Manual.py --game 'D:\SteamLibrary\steamapps\common\CloverPit' --output .\CloverPit-UA-files
   ~~~

   Скрипт перевірить оригінали за SHA-256, створить файли в `CloverPit-UA-files` і запише їхні контрольні суми в `SHA256SUMS.txt`.

3. Збережіть резервні копії двох JSON-файлів із таблиці. Скопіюйте файли з `CloverPit-UA-files` у папку гри, зберігши структуру `CloverPit_Data`.

   | Шлях від папки з `CloverPit.exe` | Дія |
   | --- | --- |
   | `CloverPit_Data/RuntimeInitializeOnLoads.json` | Замінити |
   | `CloverPit_Data/ScriptingAssemblies.json` | Замінити |
   | `CloverPit_Data/Managed/CloverPit.Ukrainian.dll` | Додати |

4. Запустіть гру у Steam і виберіть **Українська** на екрані першого запуску або в налаштуваннях мови.

## Додаткове оформлення кімнати

Додайте прапорець `--fan-art` до команди підготовки. Разом із трьома файлами локалізації скрипт створить `CloverPit_Data/CloverPit-UA-fan-art.zip`. Скопіюйте архів у `CloverPit_Data` цілим. Оформлення діє, коли в грі вибрано українську мову.

Щоб вимкнути оформлення, закрийте гру й видаліть лише `CloverPit_Data/CloverPit-UA-fan-art.zip`.

Під час запуску CloverPit завантажує `CloverPit.Ukrainian.dll`, який додає українську і вмикає її оформлення. Модуль можна зібрати з вихідного коду за допомогою `Build-Installer.ps1`.

## Повернення шрифту або файлів гри

Щоб повернути оформлення основного тексту гри, створіть поруч із `CloverPit.exe` файл `CloverPit-UA-font.txt` з одним рядком `original` і перезапустіть гру. Початкова пара — `FontMain` (Bebas Neue) і `FontMain Cyrillic` (Noto Sans Display Regular). Для відсутніх українських знаків використовується встановлений Windows Arial. Щоб повернути Bahnschrift, видаліть текстовий файл і перезапустіть гру.

Щоб зняти локалізацію, виберіть у грі будь-яку штатну мову, закрийте її, поверніть два JSON-файли з резервних копій і видаліть `CloverPit_Data/Managed/CloverPit.Ukrainian.dll`.
