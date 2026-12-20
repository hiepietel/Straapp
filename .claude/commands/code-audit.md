---
description: Ręczny code review kodu z develop i założenie zadań refaktoryzacji w backlogu (subagent code-auditor)
---

Uruchom subagenta `code-auditor` z tym zakresem: "$ARGUMENTS".

- Puste = cały `api/src` + `ui/src`, limit 8 zadań.
- Przykłady: `sync`, `api/src/Straapp.Persistence`, `ui`, `heatmap`, `since 0.3.0`, `since 2026-12-01`, `max 5`, `dry-run`
  (tylko propozycje, bez zakładania issues). Można łączyć, np. `sync max 3 dry-run`.

Agent niczego nie zmienia w kodzie i nie tworzy gałęzi - tylko zakłada issues `STR-XX Refactor: ...` (etykiety `task`, `refactor`,
priorytet, `area:*`), które potem bierze zwykły `/run-backlog` (P1 -> P2 -> P3).

Po zakończeniu przekaż człowiekowi raport agenta: tabelę założonych zadań z linkami, znaleziska poniżej limitu,
duplikaty istniejących issues i ogólną ocenę kodu. Jeśli człowiek nie chce, żeby zadania weszły do automatycznej kolejki,
może zmienić im etykietę `task` na `tech-debt`.
