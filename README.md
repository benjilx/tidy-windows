# Tidy for Windows

A tidy Desktop in one click. Tidy sorts your Desktop and Downloads into folders, names screenshots by what's in them, and sends duplicates to the Recycle Bin. Everything runs on your PC, and Undo puts it all back.

Get it free from the [Microsoft Store](https://apps.microsoft.com/detail/9NCNGH05XNVV), where it is listed as Tidy Here. Website: [tidy.here](https://tidy.here). This is the code for Tidy on Windows, and Tidy for Mac lives at [benjilx/tidy](https://github.com/benjilx/tidy). Free and open source under the [MIT license](LICENSE).

## What it does

- Tidies Desktop, Downloads, or any folder you pick. You see where every file is going first, and can uncheck any of them.
- Puts duplicates, installers for apps you already have, zips you already unzipped, and downloads that never finished in the Recycle Bin.
- Undo puts everything back, with the old names.
- On its own, if you switch it on: names screenshots from the words in them, gives "document (3)" a real name, and sorts new downloads.
- Everything runs on the PC. Nothing is uploaded, and nothing is ever deleted for good.

## Which PCs

Windows 10 (version 2004 and later) and every Windows 11, on regular 64-bit PCs, Arm PCs like Snapdragon laptops, and 32-bit PCs. Every push is tried on GitHub's PCs: Windows Server 2022 (the Windows 10 family), Windows Server 2025 (the Windows 11 family), and Windows 11 on Arm.

## Not here yet

Right-click in File Explorer, Vacuum Seal, One PDF, Storage, Keep or Trash, and Swish. Tidy Notes and Finder tags are Mac only.

## Where things are

| Folder | What it is |
| --- | --- |
| `src/Tidy.Core` | The rules: sorting, names, duplicates, moving, undo. Runs anywhere. |
| `src/Tidy` | The app. `Platform` is the part that talks to Windows, `UI` is the screens. |
| `tests/Tidy.Core.Tests` | The rules' tests. Run anywhere. |
| `tests/Tidy.Windows.Tests` | The real Recycle Bin, text reader, and registry. Run on Windows only. |
| `package` | The Microsoft Store package, its icons, and the words on the Store page. |
| `.github` | Runs on GitHub's Windows PCs on every push: the tests, `try.ps1` (uses the app like a person), and the Store package. Keeps the app and pictures. |

## Commands

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download). The rules and the screens build on Windows, Mac, or Linux. The app itself builds for Windows.

Test the rules:

```bash
dotnet test tests/Tidy.Core.Tests
```

Draw every screen, light and dark, and click through them:

```bash
dotnet run --project src/Tidy -f net10.0 -- pictures
```

Make the Windows app, one file (`win-arm64` for Arm PCs, `win-x86` for 32-bit):

```bash
dotnet publish src/Tidy -c Release -f net10.0-windows10.0.19041.0 -r win-x64 -o out
```
