# What is my PC doing?

*Cosa sta facendo il mio PC?* A Windows app that explains, in plain language, which programs connect to the internet, to whom, how often and with how much data.

[Leggi in italiano](README.it.md)

![Preview with made-up data](docs/preview.png)

> Prototype. The interface is in English and Italian: it follows the Windows language, and a button switches it.

## Why

Network monitors usually show addresses, ports and protocols. This one writes sentences a non-technical person can act on, and says "I don't know" when it doesn't.

## Features

- Live list of programs with connections, data sent and data received
- Site names and hosting companies, resolved locally
- 30-day history, stored only on your PC, which you can turn off or delete
- An alert when a program connects for the first time
- Hints about regular check-ins, large uploads and uploads while you are away

More tabs in the same window:

| Tab | What it does |
|---|---|
| Devices | Lists who is on your network and alerts you to new devices |
| Ports | Shows services exposed by your PC, router or NAS, local addresses only |
| Links, files | Shows where a link really leads; file hashes, signature and disguised programs |
| Password | Checks a password against known breaches without sending it |
| Metadata | Removes location and other hidden data from JPEG, PNG, Word, Excel and PowerPoint, in a copy |
| Startup | Lists what starts with Windows and alerts you to additions |
| Tools | Base64, hashes, JSON, JWT, DNS, password generator |

## Privacy

The app never reads traffic content and never decrypts anything. It uses the internet only when you press a button that says so:

- **Follow** contacts the link's site, without opening the page.
- **Check** sends the first 5 characters of the password's SHA-1 hash to Have I Been Pwned.
- **DNS** asks your DNS service for a name.

Device search stays on your local network. History, known devices and settings are plain text files in `%LOCALAPPDATA%\CosaFaIlMioPc`.

## Run

Requires 64-bit Windows 10 or 11. Nothing to install. Accept the administrator prompt; if you decline, the app runs in a limited mode without data amounts.

- **Portable exe:** download `CosaFaIlMioPc.exe` from [Releases](https://github.com/ale-cyber-hub/CosaFaIlMioPc/releases) and open it. It is not signed yet, so SmartScreen may warn you, and Smart App Control blocks it.
- **From source:** download the repository and double-click `Avvia.cmd`. The C# sources are compiled in memory at each start, so what runs is the code you can read.

History and settings stay in your user folder, not next to the exe.

## Limitations

- Programs using their own encrypted DNS may appear with an address only.
- Several sites can share one address, so a name is the most likely one, not a certainty.
- Program names come from the file itself and do not prove authenticity.
- With a VPN, the same data can appear twice.
- Hints are clues. This is not an antivirus.
- Sleeping devices may not answer the search. On large networks only the 254 nearest addresses are checked.
- Metadata cleaning does not support PDF, HEIC or video, and does not remove Word comments or tracked changes.
- Files signed through a Windows catalog appear as unsigned.

Only check networks and devices you own or are allowed to test.

## Development

    powershell -ExecutionPolicy Bypass -File test\Prova.ps1
    powershell -ExecutionPolicy Bypass -File test\ProvaStrumenti.ps1
    powershell -ExecutionPolicy Bypass -File strumenti\AggiornaIntervalli.ps1
    powershell -ExecutionPolicy Bypass -File strumenti\AggiornaProduttori.ps1

    powershell -ExecutionPolicy Bypass -File strumenti\CreaExe.ps1

The first two run the tests. The next two refresh the company address ranges (published by Amazon, Cloudflare, Fastly, GitHub, Google and Microsoft) and the network card makers (from the Wireshark project, GPL-2.0-or-later). The last builds `dist\CosaFaIlMioPc.exe` with the compiler included in Windows.

| Path | Contents |
|---|---|
| `src/Rete.cs` | Windows events (ETW), TCP table, DNS cache |
| `src/Modello.cs` | Counters and plain-language explanations |
| `src/Storico.cs` | History and company lookup |
| `src/Dispositivi.cs`, `src/Avvii.cs` | Devices, ports, startup items |
| `src/Controlli.cs`, `src/Metadati.cs`, `src/Strumenti.cs` | Links, files, passwords, metadata, tools |
| `src/Lingua.cs` | English and Italian |
| `src/Tema.cs`, `src/Finestra.cs`, `src/Pagine.cs` | Interface |

## License

[GPL-3.0-or-later](LICENSE)
