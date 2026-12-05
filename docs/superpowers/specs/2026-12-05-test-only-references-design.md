# Testexklusive Verwendungen

Die Analyse soll nicht auf MediatR-Requests oder Klassen mit einem bestimmten Namen beschränkt bleiben. Alle Nicht-Testklassen und ihre Methoden sind Kandidaten, ohne Namens- oder DI-Filter. Die neue Regel meldet einen Kandidaten nur bei mindestens einer direkten Referenz aus Tests und keiner direkten Referenz aus Produktionscode. Selbstreferenzen zählen nicht. Transitive Aufrufanalyse sowie die Ableitung externer oder indirekter Laufzeitverwendungen sind nicht Teil der Prüfung.

`[UsedImplicitly]` auf einer Klasse nimmt sie und ihre Methoden von der neuen Prüfung aus. Die Klasse bleibt eine mögliche Quelle produktiver Referenzen auf andere Symbole. Die bestehende MediatR-Regel `ROL001` respektiert das Attribut ebenfalls und behält ansonsten ihr bisheriges Verhalten.

## Ansätze

- Separate Regel mit gemeinsam genutzter Testerkennung (gewählt): neue Warnungen sind unabhängig von `ROL001` konfigurierbar und dessen bisherige Semantik bleibt erhalten.
- `ROL001` für alle Symbole umwidmen: spart eine Diagnose-ID, würde aber bestehende Konfigurationen und Erwartungen an die MediatR-Regel verändern.
