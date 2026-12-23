# Änderungen

Der Release-Workflow übernimmt den Abschnitt der jeweiligen Version in die Release-Notizen.

## v0.2.0

- **Netzwerk**: Ein neu verbundener Adapter (VPN, Wechsel von WLAN auf LAN) erzeugt keine riesige Spitze im Verlauf mehr.
- **Sensoren**: Lassen sich die Hardware-Sensoren nicht öffnen, zeigt die App das an und versucht es automatisch weiter.
- **PawnIO**: Fehlt der Treiber, erscheint ein Hinweis mit Link (in den Einstellungen abschaltbar). Nach der Installation kommen die CPU-Werte ohne Neustart der App dazu. Ryzen-CPUs zeigen ohne Treiber nicht mehr 0 °C und 0 W an.
- **Autostart**: Gestartet wird jetzt eine geschützte Kopie in `C:\Program Files\SidebarDiagnostics`, damit Programme ohne Administratorrechte die Exe nicht austauschen können. Ein vorhandener Autostart wird beim ersten Start dieser Version umgestellt.
- **Download**: Die Variante ohne .NET-Installation ist jetzt ein Zip statt einer einzelnen Exe.

**Update von v0.1.0:** die laufende App über das Tray-Symbol beenden, dann die neue Version starten.

## v0.1.0

- Erste Version.
