# Luma PDF

[![Windows CI](https://github.com/AkeksanderS/Luma-PDF/actions/workflows/windows.yml/badge.svg?branch=main)](https://github.com/AkeksanderS/Luma-PDF/actions/workflows/windows.yml)
[![Windows x64](https://img.shields.io/badge/Windows-x64-0078D4)](https://github.com/AkeksanderS/Luma-PDF/releases)

**1.4.2 · Установка и обновления · Windows x64**

[Скачать из опубликованных релизов](https://github.com/AkeksanderS/Luma-PDF/releases) · [Сборки Windows](https://github.com/AkeksanderS/Luma-PDF/actions/workflows/windows.yml) · [Участие в разработке](CONTRIBUTING.md)

Программа для чтения, печати и организации PDF на Windows. Открывайте несколько документов во вкладках, находите текст, ставьте закладки и сохраняйте изменения в отдельную копию. Для чтения не нужны аккаунт и подключение к интернету.

[English](README.en.md) · [Подпись и WinGet](DISTRIBUTION.md)

## Установка и обновления

Для новой установки выберите «Только для меня» без повышения прав или установку для всех с правами администратора. При обновлении сохраните прежний режим. Приложение можно выбрать через «Открыть с помощью»; просмотрщик по умолчанию Windows не заменяется автоматически.

«Меню → Проверить обновления на GitHub…» обращается к GitHub только по запросу. Браузер откроется с вашего согласия. Загрузка и установка — вручную. Черновики не видны.

## Запуск

Распакуйте ZIP целиком, закройте предыдущую версию и запустите `LumaPdf.exe`. Среда .NET включена. Текущий режим указан в «Меню → О программе».

| Вариант | Где хранятся настройки и закладки |
| --- | --- |
| Portable | `Data` рядом с программой. Оставьте `portable.flag` рядом с EXE. Нужны права записи в папку. |
| Desktop | `%LocalAppData%\LumaPdf`. Запускается из распакованной папки или после установки через Inno Setup. |

## Управление

| Действие | Клавиши |
| --- | --- |
| Открыть несколько PDF | Ctrl+O или перетащите файлы в окно |
| Выбрать страницы для печати | Ctrl+P |
| Вернуть закрытый файл | Ctrl+Shift+T |
| Скрыть боковую панель | F4 |
| Найти текст / поставить закладку | Ctrl+F / Ctrl+D |
| Увеличить фрагмент | Ctrl + колёсико |
| Скрыть панели / выйти | F11 / Esc |

В меню «Вид» доступны разворот и ночной фильтр. В настройках чтения можно менять скорость прокрутки и включить восстановление вкладок. При включённом «Листать между PDF» на границе файла сделайте паузу 350 мс и прокрутите ещё раз.

## Печать

Выберите весь документ, текущую страницу или диапазон (`1-3,5,8`). Номера сортируются, повторы удаляются. Доступны A3, A4 и A5, 1, 2 или 4 страницы на сторону, буклет и оттенки серого. Печать растровая, 150 / 180 / 300 dpi. Ночной фильтр на бумагу не переносится. Перед отправкой проверьте бумагу и дуплекс в системном диалоге: возможности зависят от принтера. Предпросмотр приблизительный.

## Разработка

Стек: C#, WPF, .NET 10, PDFtoImage/PDFium, SkiaSharp, PdfPig и PDFsharp. Перед распространением проверьте лицензии и уведомления сторонних компонентов.

Windows x64, .NET SDK 10, PowerShell из корня проекта:
```powershell
dotnet restore LumaPdf.sln --locked-mode
dotnet build LumaPdf.sln -c Release --no-restore
dotnet test LumaPdf.sln -c Release --no-build
dotnet publish src/LumaPdf.App -c Release -r win-x64 --self-contained true -p:RestoreLockedMode=true
```
Запуск: `src/LumaPdf.App/bin/Release/net10.0-windows/win-x64/publish/LumaPdf.exe`.


Для Portable создайте пустой `portable.flag` в копии папки `publish`. Для установщика откройте `installer/LumaPdf.iss` в Inno Setup 6 и нажмите Compile. Конфигурация GitHub Actions предусматривает сборку установщика на Windows с установленным Inno Setup 6.

[Руководство](READER-RU.txt) · [Изменения](RELEASE_NOTES.md) · [Безопасность](SECURITY.md) · [Данные](PRIVACY.md)
