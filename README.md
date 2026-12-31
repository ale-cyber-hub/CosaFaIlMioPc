# Cosa sta facendo il mio PC?

*"What is my PC doing?"* A Windows app that explains, in plain language, which programs connect to the internet, to whom, how often and with how much data.

[Leggi in italiano](README.it.md)

![Preview with made-up data](docs/anteprima.png)

> Prototype. The interface is currently in Italian only.

## Why

Network monitors usually show addresses, ports and protocols. This one writes sentences a non-technical person can act on, and says "I don't know" when it doesn't.

## Features

- Live list of programs with connections, data sent and data received
- Site names and hosting companies, resolved locally
- 30-day history, stored only on your PC, which you can turn off or delete
- An alert when a program connects for the first time
- Hints about regular check-ins, large uploads and uploads while you are away

## Privacy

The app never reads traffic content, never decrypts anything and never sends data anywhere. History is a plain text file in `%LOCALAPPDATA%\CosaFaIlMioPc`.

## Run

Requires 64-bit Windows 10 or 11. Nothing to install: double-click `Avvia.cmd` and accept the administrator prompt. If you decline, the app runs in a limited mode without data amounts.

The C# sources are compiled in memory at each start, so what runs is the code you can read.

## Limitations

- Programs using their own encrypted DNS may appear with an address only.
- Several sites can share one address, so a name is the most likely one, not a certainty.
- Program names come from the file itself and do not prove authenticity.
- With a VPN, the same data can appear twice.
- Hints are clues. This is not an antivirus.

## Development

    powershell -ExecutionPolicy Bypass -File test\Prova.ps1
    powershell -ExecutionPolicy Bypass -File strumenti\AggiornaIntervalli.ps1

The first command runs the tests. The second refreshes `dati/intervalli.txt` from the address lists published by Amazon, Cloudflare, Fastly, GitHub, Google and Microsoft.

| Path | Contents |
|---|---|
| `src/Rete.cs` | Windows events (ETW), TCP table, DNS cache |
| `src/Modello.cs` | Counters and plain-language explanations |
| `src/Storico.cs` | History and company lookup |
| `src/Tema.cs`, `src/Finestra.cs` | Interface |

## License

[GPL-3.0-or-later](LICENSE)
