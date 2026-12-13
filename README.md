# Sidebar Diagnostics

Schlanke Seitenleiste für den Windows-Desktop, die Hardware-Werte live anzeigt, mit Verlaufsgrafiken.

- **Uhrzeit** mit Datum
- **CPU**: Auslastung (mit Verlauf), Last je Kern, Temperatur (mit Verlauf), Takt, Leistung
- **RAM**: Belegung (mit Verlauf), belegt/gesamt
- **GPU** (NVIDIA, AMD, Intel; jede Karte einzeln): Auslastung, Temperatur inkl. Hotspot, VRAM (jeweils mit Verlauf), Kern- und Speichertakt, Lüfter, Leistung
- **Netzwerk**: Download und Upload (mit Verlauf)
- **Laufwerke**: Füllstand und freier Platz je Laufwerk

Die Leiste dockt links oder rechts an und reserviert auf Wunsch Bildschirmplatz (wie die Taskleiste), damit maximierte Fenster sie nicht überdecken. Temperaturen werden bei einstellbaren Schwellen gelb bzw. rot.

## Voraussetzungen

- Windows 10 oder 11 (x64)
- [.NET 11 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/11.0) (zum Bauen: .NET 11 SDK)
- Für **CPU-Temperaturen**: den Treiber [PawnIO](https://pawnio.eu/) installieren. Ohne ihn fehlen die CPU-Temperaturen, alles andere funktioniert.

Die App startet mit Administratorrechten, weil die Hardware-Sensoren das verlangen.

## Download

Fertige Exe-Dateien gibt es unter [Releases](https://github.com/m8ai/SidebarDiagnostics/releases): eine kleine Variante (braucht die .NET 11 Desktop Runtime) und eine eigenständige Variante ohne .NET-Installation.

## Bauen und starten

```powershell
dotnet build src/SidebarDiagnostics/SidebarDiagnostics.csproj
```

Zum Starten aus der Konsole muss diese als Administrator laufen:

```powershell
dotnet run --project src/SidebarDiagnostics
```

Eine einzelne `.exe` erzeugen:

```powershell
dotnet publish src/SidebarDiagnostics/SidebarDiagnostics.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

Jeder Push baut außerdem über GitHub Actions eine fertige `.exe` (Artefakt `SidebarDiagnostics-win-x64`).

Ein neues Release entsteht über **Actions → Release → Run workflow** (Version eingeben, z. B. `v0.2.0`) oder durch Pushen eines Versions-Tags. Die Versionsnummer der Exe wird aus dem Tag übernommen.

## Bedienung

- **Tray-Symbol**: Linksklick blendet die Leiste ein oder aus, Rechtsklick öffnet das Menü (Einstellungen, Seite wechseln, Beenden).
- **Rechtsklick auf die Leiste** öffnet dasselbe Menü.
- **Einstellungen**: Seite, Bildschirm, Breite, Deckkraft, Aktualisierungsrate, Verlaufslänge, Bereiche ein-/ausblenden und sortieren, Warnschwellen, Autostart.

Einstellungen (`settings.json`) und Protokoll (`log.txt`) liegen in `%APPDATA%\SidebarDiagnostics`.

Der Autostart läuft über die Windows-Aufgabenplanung (Aufgabe „SidebarDiagnostics“), weil nur so eine App mit Administratorrechten ohne UAC-Abfrage bei der Anmeldung starten kann.

## Aufbau

| Ordner | Inhalt |
|---|---|
| `Monitoring/` | Sensor-Abfrage im Hintergrund (LibreHardwareMonitor für CPU/GPU, Windows-APIs für RAM, Netzwerk und Laufwerke) |
| `ViewModels/` | Bereiche und Zeilen der Leiste, Formatierung, Verlaufspuffer |
| `Controls/` | Verlaufsgrafik (`Sparkline`), Kernbalken, Füllbalken; direkt gezeichnet, daher sparsam |
| `Interop/` | AppBar-Registrierung (Bildschirmplatz reservieren) und Win32-Aufrufe |
| `Views/` | Seitenleiste und Einstellungsfenster |
| `Services/` | Tray-Symbol und Autostart |

## Lizenzen

Die Sensoren liest [LibreHardwareMonitorLib](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) (MPL-2.0).
