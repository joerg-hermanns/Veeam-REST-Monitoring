# Schritt 3b: HTML-Dashboard

[English](../3b-dashboard.md) · **Deutsch**

**Am einfachsten:** Doppelklick auf `VeeamRestMonitor.exe`. Beim ersten Mal startet die Einrichtung, danach öffnet sich das Dashboard im Browser.

Auf der Kommandozeile:

```powershell
.\VeeamRestMonitor.exe html --out "C:\Reports\veeam.html" --open
```

Das Ergebnis ist eine einzelne Datei ohne externe Abhängigkeiten. Sie lässt sich verschicken, archivieren oder über einen Webserver bereitstellen
und passt sich hellem und dunklem Design an.

> Die Seite enthält Job-, Server- und Repository-Namen. Stelle sie nur intern und möglichst mit Zugriffsschutz bereit.

## Laufend aktualisieren

**Variante A – Fenster offen lassen** (z. B. für einen Wandmonitor). Die Seite lädt sich selbst neu:

```powershell
.\VeeamRestMonitor.exe html --out "C:\Reports\veeam.html" --open --watch 5
```

**Variante B – Aufgabenplanung**, läuft auch ohne Anmeldung. In einer PowerShell als Administrator, Pfade anpassen:

```powershell
$aktion   = New-ScheduledTaskAction -Execute "C:\Tools\VeeamRestMonitor\VeeamRestMonitor.exe" -Argument 'html --out "C:\Reports\veeam.html"'
$zeitplan = New-ScheduledTaskTrigger -Once -At (Get-Date) -RepetitionInterval (New-TimeSpan -Minutes 15)
Register-ScheduledTask -TaskName "Veeam Dashboard" -Action $aktion -Trigger $zeitplan -User "SYSTEM"
```

**Variante C – PRTG schreibt es mit:** Option `--html` am Sensor, siehe [PRTG-Sensor](3a-prtg-sensor.md#34-varianten).

Schlägt eine Abfrage fehl, zeigt die Seite deutlich „No data from the Veeam server“ („Keine Daten vom Veeam-Server“) statt eines veralteten grünen Standes. Bei Variante C
bleibt die letzte Seite stehen, dort meldet PRTG den Fehler; achte auf das Feld „As of“ („Stand“).
