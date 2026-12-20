---
description: Przygotowuje wydanie - pull request develop -> main (hiepietel/Straapp). Merge robi człowiek.
---

Przygotuj wydanie `develop` -> `main`. **Nie merguj** - merge do `main` robi wyłącznie człowiek w GitHubie.

1. `git fetch origin`. `git log --oneline origin/main..origin/develop` - pusto = nic do wydania, zakończ.
2. Wersje: `git show origin/main:VERSION` i `git show origin/develop:VERSION`. `develop` musi mieć wyższą wersję
   (każde zadanie podbiło minor) - wydanie nie podbija wersji. Brak `VERSION` w `main` = pierwsze wydanie z wersjonowaniem (OK).
   Inaczej zatrzymaj się i opisz problem.
3. Zbierz listę zmian: commity squash z `origin/main..origin/develop` (tytuł, `Refs: STR-XX`, numer PR) i zamknięte issues.
   Wypisz kroki ręczne z PR-ów zadań (migracje bazy, nowe sekrety, zmiany w `infra/k8s`) - do zrobienia przy deployu.
4. Jeśli otwarty PR `develop` -> `main` już istnieje (`gh pr list -R hiepietel/Straapp --base main --head develop`), zaktualizuj jego opis;
   inaczej utwórz: `gh pr create -R hiepietel/Straapp --base main --head develop --title "release: vX.Y.Z" --body ...`
   (treść: wersja, lista zadań STR-XX z linkami do PR, wynik CI, kroki ręczne przy deployu;
   na końcu `🤖 Generated with [Claude Code](https://claude.com/claude-code)`).
5. CI (`ci.yml`) działa na każdy push i PR. Job `version` na PR do `main` wymaga, by `VERSION` w `develop` był wyższy niż
   w `main` (to samo co punkt 2); po merge sprawdza to samo na pushu do `main`. Poczekaj na przebieg dla `git rev-parse origin/develop`
   (`gh` 2.4 nie zna `--branch`: `gh run list -R hiepietel/Straapp --workflow ci.yml --limit 20 --json databaseId,headSha,event,status,conclusion --jq '[.[]|select(.headSha=="<sha>" and .event=="pull_request")][0]'`,
   potem `gh run watch <databaseId> -R hiepietel/Straapp --exit-status`). Czerwone = napisz człowiekowi, co pada
   (`gh run view <id> --log-failed`), i odradź merge do czasu poprawki (osobny PR `fix/...` do `develop`).
6. Napisz człowiekowi link do PR i wynik CI i przypomnij: merge w GitHubie metodą **"Create a merge commit"** (nie squash, nie rebase),
   żeby `main` i `develop` nie rozjechały się w historii. Po merge: deploy z własnej maszyny (`./infra/deploy.sh root@<server>`),
   z krokami ręcznymi z punktu 3. Nic nie trzeba robić z `develop`.
