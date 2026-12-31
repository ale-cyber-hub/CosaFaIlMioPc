# Cosa sta facendo il mio PC?

Un'app per Windows che spiega in parole semplici quali programmi si collegano a internet, verso chi, quante volte e con quanti dati.

[Read in English](README.md)

![Anteprima con dati inventati](docs/anteprima.png)

> È un prototipo. L'interfaccia è in italiano e in inglese: segue la lingua di Windows e si cambia con un pulsante.

## Cosa fa

- Elenco in tempo reale dei programmi, con collegamenti e dati inviati e ricevuti
- Nomi dei siti e aziende che li ospitano, riconosciuti sul PC
- Cronologia di 30 giorni, solo sul tuo PC, che puoi disattivare o cancellare
- Avviso quando un programma si collega per la prima volta
- Indizi su collegamenti regolari, grandi invii e invii mentre non ci sei

## Privacy

L'app non legge il contenuto del traffico, non decifra nulla e non invia dati. La cronologia è un file di testo in `%LOCALAPPDATA%\CosaFaIlMioPc`.

## Avvio

Serve Windows 10 o 11 a 64 bit. Non c'è nulla da installare. Conferma i permessi di amministratore; se li rifiuti, parte in modalità limitata, senza quantità di dati.

- **Exe portatile:** scarica `CosaFaIlMioPc.exe` dalle [Release](https://github.com/ale-cyber-hub/CosaFaIlMioPc/releases) e aprilo. Non è ancora firmato: SmartScreen può mostrare un avviso e Smart App Control lo blocca.
- **Dai sorgenti:** scarica il repository e fai doppio clic su `Avvia.cmd`.

Cronologia e impostazioni restano nella tua cartella utente, non accanto all'exe.

## Limiti

- I programmi con un proprio DNS cifrato possono comparire con il solo indirizzo.
- Più siti possono condividere un indirizzo: il nome è il più probabile, non una certezza.
- Il nome del programma è quello dichiarato dal file: non prova che sia autentico.
- Con una VPN gli stessi dati possono comparire due volte.
- Gli avvisi sono indizi: non è un antivirus.

## Licenza

[GPL-3.0-or-later](LICENSE)
