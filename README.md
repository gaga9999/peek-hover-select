# Peek Hover Select

Mouse-over auf eine Taskleisten-Miniatur aktiviert das Fenster — ohne Klick. Windows 10.

Dieses Repository enthält keine personenbezogenen Daten: keine Namen, keine E-Mail-Adressen, keine Benutzerpfade. Logs und Binärdateien sind nicht eingecheckt.

---

## Version 1 — Kurzfassung

Peek Hover Select ist ein kleiner Hintergrundhelfer für Windows 10. Bleibt der Mauszeiger kurz auf der Miniatur in der Taskleisten-Vorschau stehen, klickt der Helfer die Miniatur automatisch an und das zugehörige Fenster wird ausgewählt. Ein eigener Klick ist nicht nötig; die Vorschau schließt sich wie bei einem normalen Klick.

---

## Version 2 — Ausführliche Beschreibung

Beim Überfahren eines Taskleisten-Buttons zeigt Windows eine Vorschau der offenen Fenster. Ein einfaches Darüberfahren blendet das Fenster nur als Peek ein; zum Umschalten muss man die Miniatur normalerweise anklicken.

Der Helfer ergänzt genau diesen fehlenden Schritt:

- Er erkennt, wann die Vorschau sichtbar ist und wo die Miniatur liegt.
- Sobald der Zeiger im Vorschaubereich der Miniatur ruht (Standard: 100 ms), löst er einen Linksklick auf die Miniatur aus.
- Windows übernimmt den Rest: Das Fenster kommt in den Vordergrund, die Vorschau schließt sich — identisch zum manuellen Klick.

Sicherheitsnetz:

- Der Klick erfolgt nur im Vorschaubereich der Miniatur, nicht auf der Titelleiste oder dem Schließen-Knopf.
- Bei gedrückter Maustaste wird nicht geklickt.
- Pro Miniatur wird höchstens einmal geklickt (Sperrzeit 1,1 s).
- Der Helfer zeichnet nichts auf den Bildschirm und verändert keine Fenster.

Der Helfer läuft im Hintergrund und kann über den Autostart-Eintrag bei jeder Anmeldung starten.

---

## Version 3 — Technische Details

- **Sprache/Form:** C# (.NET Framework 4.x), WinExe, eine einzelne EXE, keine Installation.
- **Prozess:** Endlosschleife mit 60 ms Takt, DPI-aware; keine Fenster, keine sichtbare Oberfläche.
- **Vorschau-Erkennung:** Fensterklasse `TaskListThumbnailWnd`. Die Miniatur wird primär über UI Automation ermittelt (`TaskListOverlayWnd` im Baum des Vorschaufensters), sekundär über einen Farb-Fallback im Screenshot (einfarbige Titelleiste, Kantenerkennung mit Textlücken-Überbrückung).
- **Geometrie:** Kartenhöhe und Titelleistenhöhe werden aus der DPI-Skalierung berechnet (149,3 bzw. 32,7 logische Pixel bei 100 %). Der Vorschaubereich ist die Karte ohne Titelleiste.
- **Auslösung:** Verweildauer 100 ms im Vorschaubereich, stabile Cursorposition, kein gedrückter Mausbutton, Cooldown 1,1 s.
- **Klick:** `SendInput` mit `LEFTDOWN`/`LEFTUP` an der aktuellen Cursorposition; die Aktivierung übernimmt die Taskleiste selbst.
- **Log:** `%LOCALAPPDATA%\PeekHoverSelect\peek-hover.log`.
- **Grenzen:** Windows 10 mit klassischer Taskleiste; Vorschauen müssen aktiviert sein; sehr kurzes Überstreichen kann bereits auslösen; Administrator-Fenster verhalten sich wie beim manuellen Klick.

---

## Ablauf

```mermaid
flowchart TD
    A["Mauszeiger über Taskleisten-Miniatur"] --> B{"Vorschau sichtbar?"}
    B -- "nein" --> A
    B -- "ja" --> C["Miniatur ermitteln<br/>UIA: TaskListOverlayWnd"]
    C -- "nicht gefunden" --> D["Fallback:<br/>Titelleisten-Farbe im Screenshot"]
    C -- "gefunden" --> E{"Zeiger im<br/>Vorschaubereich?"}
    D --> E
    E -- "nein" --> A
    E -- "ja" --> F{"Verweildauer ≥ 100 ms?"}
    F -- "nein" --> A
    F -- "ja" --> G{"Maustaste gedrückt?"}
    G -- "ja" --> A
    G -- "nein" --> H["SendInput:<br/>Linksklick auf Miniatur"]
    H --> I["Windows aktiviert das Fenster,<br/>Vorschau schließt"]
    I --> A
```

---

## Bauen

```powershell
.\build.ps1
```

Das Skript nutzt den C#-Compiler des installierten .NET Framework und bindet die UI-Automation-Assemblies aus dem GAC ein. Es erzeugt `PeekHighlight.exe` im Projektordner.

## Starten

```powershell
.\PeekHighlight.exe
```

## Deaktivieren

```powershell
Stop-Process -Name PeekHighlight
Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'PeekHoverSelect'
```
