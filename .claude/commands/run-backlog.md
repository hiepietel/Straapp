---
description: Realizuje po kolei otwarte zadania z GitHub Issues (hiepietel/Straapp) - backlog-runner (feature/STR-XX + PR), backlog-verifier (testy), backlog-reviewer (code review + squash merge do develop)
---

Przejdź przez backlog projektu (GitHub Issues, etykieta `task`) w pętli. Przepływ gałęzi:
`feature/STR-XX` (od `develop`) -> PR do `develop` -> squash merge po weryfikacji i code review.
**`main` zmienia tylko człowiek** (komenda `/release` = PR `develop` -> `main`); w tej pętli nic nie trafia na `main`.

0. Start: `git fetch origin`. Gałąź `origin/develop` musi istnieć - jeśli nie ma, zatrzymaj się i napisz człowiekowi
   (nie twórz jej sama w pętli). `git switch develop && git pull --ff-only origin develop`, drzewo czyste (poza atrapami sandboxa).
   `cat VERSION` - zapamiętaj wersję startową.
1. Pobierz otwarte zadania: `gh issue list -R hiepietel/Straapp --label task --state open --json number,title,labels,body --limit 200`
   (jeśli `gh` nie jest w PATH: `export PATH="$PATH:/c/Program Files/GitHub CLI"`).
   Wybierz następne: najpierw P1, potem P2, potem P3; w obrębie priorytetu według numeru STR; pomijaj
   zadania z etykietą `blocked` i te, których zależności (`**Zależy od:** #N` w treści) są jeszcze otwarte.
   $ARGUMENTS może zawęzić zakres (np. "tylko P1" albo "STR-4").
2. Uruchom subagenta `backlog-runner` z ID tego zadania i numerem issue. Jedno zadanie na jedno wywołanie.
   Kończy commitem na `feature/STR-XX`, pushem tej gałęzi i PR do `develop`. Raport "zablokowane" = pomiń zadanie i wróć do punktu 1.
3. Uruchom subagenta `backlog-verifier` z ID zadania, numerem issue, gałęzią i numerem PR z raportu runnera.
   Verifier niezależnie sprawdza build, wszystkie testy, format, UI, CI, kryteria akceptacji i zasady projektu,
   nie zmienia kodu, niczego nie pushuje ani nie merguje; werdykt zapisuje komentarzem w PR.
4. Po `Verifier: PASS` uruchom subagenta `backlog-reviewer` (ID, issue, PR). Reviewer robi code review; przy OK podbija
   wersję **minor** na gałęzi feature (liczoną od `origin/develop`, bez podwójnego podbicia - zasada w backlog-reviewer.md),
   sprawdza wersję i CI, robi squash merge do `develop`, usuwa gałąź i zamyka issue.
5. FAIL (od verifiera albo reviewera): wyślij raport do **tego samego** subagenta `backlog-runner` (SendMessage - kontynuuje
   z kontekstem); po jego poprawce (nowy commit wypchnięty na `feature/STR-XX`) uruchom znów verifiera, a po PASS reviewera.
   Maksymalnie 3 rundy poprawek na zadanie (FAIL verifiera i FAIL reviewera liczą się razem). Po trzecim FAIL:
   nic nie merguj, PR zostaw otwarty z komentarzem "Blokada:" i ostatnim raportem (gałąź zostaje dla człowieka),
   w issue `blocked` + ten sam komentarz, zdejmij `in-progress`, `git switch develop` i bierz następne zadanie.
6. Po OK reviewera sprawdź sam krótko: PR zmergowany (`gh pr view <PR> -R hiepietel/Straapp --json state,mergeCommit`), `git switch develop &&
   git pull --ff-only origin develop`, `git status -sb` (zgodny z `origin/develop`), `git log -1` w `develop` (commit squash
   w Conventional Commits z `Refs: STR-XX` + `Closes #N`), `cat VERSION` = minor wyższy niż przed zadaniem (dokładnie o 1),
   issue zamknięte, gałąź feature usunięta.
7. Wróć do punktu 1.

$ARGUMENTS może zawierać limit liczby zadań, np. "max 3" - wtedy zatrzymaj się po tylu zadaniach.

Wznawianie: zadanie z etykietą `in-progress` (przerwane w połowie) bierz jako pierwsze - sprawdź gałąź `feature/STR-XX`
(lokalnie i na `origin`), PR (`gh pr list -R hiepietel/Straapp --head feature/STR-XX --state all`) i ostatnie werdykty w komentarzach PR,
i wznów od właściwego kroku: brak PR = runner; PR bez aktualnego `Verifier: PASS` = verifier; jest PASS = reviewer.
Niezacommitowane zmiany tego zadania: dokończ je (runner) albo cofnij i zacznij od nowa.

Zatrzymaj się, gdy:
- nie ma już otwartych zadań do zrobienia, albo
- zadanie ma etykietę `blocked` (blokada wymagająca człowieka) - wtedy pomiń je i bierz kolejne,
  a jeśli wszystkie pozostałe zależą od zablokowanego, zakończ.

Zmiana poza zadaniem z backlogu (ręczna poprawka, docs, konfiguracja agentów) też idzie przez gałąź i PR do `develop`
(np. `chore/<opis>`) i podbija wersję **patch**: `bash infra/scripts/version/bump-version.sh patch` +
commit `chore(release): bump version to X.Y.Z` (sprawdza `check-version.sh --base origin/develop`).

Issues `tech-debt` nie są brane automatycznie - człowiek zamienia wybrane na zadania (etykieta `task`, tytuł `STR-XX ...`).

Deploy nie jest częścią pętli: `infra/deploy.sh` uruchamia człowiek po wydaniu.

Na koniec wypisz tabelę: ID, issue, PR, zadanie, status, wersja po zadaniu, rundy poprawek, krótka uwaga
(np. migracja bazy albo krok ręczny na serwerze). Pod tabelą przypomnij:
"`develop` jest przed `main` o N zadań - wydanie: `/release`".
