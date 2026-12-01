# Ручне встановлення CloverPit UA

Архів підтримує Windows і Steam-збірку **22785177**. Для ручного встановлення використайте файли з каталогу `manual/`.

1. Закрийте CloverPit і розпакуйте архів. Відкрийте папку з `CloverPit.exe`.
2. Збережіть копії чинних `CloverPit_Data/ScriptingAssemblies.json` і `CloverPit_Data/RuntimeInitializeOnLoads.json`.
3. Скопіюйте `CloverPit.Ukrainian.dll` у `CloverPit_Data/Managed/`. Якщо хочете додаткове оформлення кімнати, скопіюйте також `CloverPit-UA-fan-art.zip` у `CloverPit_Data/`.
4. Додайте `"CloverPit.Ukrainian.dll"` до кінця масиву `names` у `ScriptingAssemblies.json`, а в кінець `types` допишіть `16`. Якщо запис уже є, залиште його на місці. Обидва масиви мають бути однакової довжини.
5. Додайте до масиву `root` у `RuntimeInitializeOnLoads.json` такий запис, якщо його ще немає.

   ```json
   {
     "assemblyName": "CloverPit.Ukrainian",
     "nameSpace": "CloverPit.Ukrainian",
     "className": "Locale",
     "methodName": "Initialize",
     "loadTypes": 1,
     "isUnityClass": false
   }
   ```

6. Збережіть записи інших модулів. Запустіть гру зі Steam і виберіть **Українська**.

## Видалення

Перемкніться в грі на іншу мову й закрийте її. Видаліть `CloverPit.Ukrainian.dll` із `names` і відповідний елемент із `types`. У `RuntimeInitializeOnLoads.json` видаліть об’єкт ініціалізації `CloverPit.Ukrainian`. Після цього видаліть DLL і, якщо встановили оформлення, `CloverPit_Data/CloverPit-UA-fan-art.zip`. Записи CloverPit PL та інших модулів збережіть.

Щоб прибрати тільки оформлення кімнати, закрийте гру й видаліть `CloverPit_Data/CloverPit-UA-fan-art.zip`.

## Підготовка файлів через Python

Для чистої Steam-збірки **22785177** можна відтворити файли з патча. Потрібен Python 3.10 або новіший. Запустіть команду в розпакованій папці архіву.

```powershell
python .\Prepare-Manual.py --game 'D:\SteamLibrary\steamapps\common\CloverPit' --output .\CloverPit-UA-files
```

Параметр `--fan-art` також готує архів оформлення. Скрипт перевіряє контрольні суми чистої гри й записує результат і `SHA256SUMS.txt` в окрему папку. Якщо гра вже має CloverPit PL або інші модулі, перенесіть DLL і за потреби архів оформлення, а записи додайте до чинних маніфестів за кроками 4 і 5.

## Оформлення шрифту

Для штатного оформлення створіть поряд із `CloverPit.exe` файл `CloverPit-UA-font.txt` з одним рядком `original` і перезапустіть гру. У цьому режимі використовуються Bebas Neue та Noto Sans Display із підстановкою Windows Arial для відсутніх українських літер. Щоб повернути Bahnschrift, видаліть цей файл і перезапустіть гру.
