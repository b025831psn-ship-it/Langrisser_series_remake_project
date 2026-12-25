# 랑그릿사 드라마틱 에디션 PC 리마스터

새턴판 랑그릿사 I·II를 PC용으로 다시 만드는 프로젝트. 화면은 Godot 4.8(.NET), 규칙은 엔진과 분리한 C#.

## 먼저 읽을 것

1. `private/HANDOVER.md`: 지금 상태, 사용자의 결정, 남은 일. **일을 시작하기 전에 반드시 읽는다.**
2. `private/memory/INDEX.md`: 주제별 상세 노트의 목록. 맡은 일에 해당하는 노트만 골라 읽는다.
3. `README.md`: 도구와 빌드 방법. `docs/`: 원작 프로그램 분석.

`private/`와 `pc/data/`는 git에 없고 이 PC에만 있다. 작업 폴더에서는 링크로 이어져 있다. 보이지 않으면 먼저 지금 위치가 저장소 맨 위인지 보고, 전체 경로로 다시 확인한다. 그래도 없으면 추측으로 진행하지 말고 사용자에게 알린다.

## 절대 규칙

- **이 저장소는 공개다.** 게임에서 나온 것(소리, 그림, 표, 대사, 번역, 영상)과 `private/`의 내용은 커밋하지 않는다. `git add -f` 금지. 커밋 전에 `git status`로 확인한다.
- **`git clean -x`, `git clean -X` 금지.** 무시된 폴더인 `pc/data`와 `private`가 지워진다. 작업 폴더(worktree)에서는 이 두 폴더가 원본으로 이어진 링크이므로, 그 안의 파일을 지우거나 고치면 모든 작업 폴더에 바로 반영된다.
- `pc/data`를 바꾸는 작업은 한 번에 하나만 한다. 바꾸기 전에 해당 파일을 `out/`에 복사해 둔다.
- 푸시, 게임 폴더 덮어쓰기, 삭제는 사용자가 요청했을 때만 한다.
- 원작 재현이 기준이다. 움직임, 시간, 규칙을 지어내지 말고 `docs/`와 분석 자료에서 찾는다. 일부러 다르게 만든 곳은 노트에 적혀 있으니 "고치지" 않는다.

## 구조

- `pc/Rules`: 게임 규칙. Godot을 참조하지 않는다. `pc/Rules.Tests`: 원작 기록과 비교하는 시험. `pc/Rules.Fuzz`: 무작위 게임.
- `pc/Game`: 화면과 조작. `ScriptPlayer.cs`에 사람 없이 조작하는 명령이 있다.
- `tools/`: 디스크 추출, 자료 변환, 포장(`pcpack.py`). `tools/verify/`: 원작 기계어를 직접 돌려 비교.

## 검사 (저장소 맨 위 폴더에서)

이 PC의 .NET 10과 Godot은 PATH에 없다. 명령 창마다 먼저 하나를 실행한다: PowerShell은 `. .\private\env.ps1`, Git Bash는 `. private/env.sh`. 그러면 `dotnet`과 `godot`을 그대로 쓸 수 있다. 자세한 것은 `private/윈도우_환경.md`.

```sh
dotnet build pc/Game/Game.csproj
dotnet test pc/Rules.Tests --filter "FullyQualifiedName!~Whole"          # 빠른 시험
dotnet test pc/Rules.Tests --filter "FullyQualifiedName~WholeScenarioTests"
dotnet test pc/Rules.Tests --filter "FullyQualifiedName~WholeGameTests"  # 오래 걸림
dotnet run -c Release --project pc/Rules.Fuzz -- 700
```

- 규칙이나 `pc/data/golden`을 바꿨으면 시험 세 묶음을 모두, 화면만 바꿨으면 빌드와 자동 게임을 돌린다. 자세한 기준은 `private/memory/pc-merging.md`.
- 새 작업 폴더에서는 먼저 한 번 `dotnet build pc/Game/Game.csproj`와 `godot --headless --path pc/Game --import`를 돌린다.
- PowerShell에서 `godot`에 게임용 인자를 넘길 때는 `--`를 따옴표로 감싼다: `'--'`.
- 고도는 `--headless`로 돌린다. 창을 띄워야 하면 먼저 사용자에게 말한다.
- 사진과 결과물은 `out/`에 둔다(git에서 무시됨).

## 일하는 방식

- 사용자는 프로그래밍 경험이 없다. 한국어로, 전문 용어 없이 짧게 쓴다.
- 고를 것이 있으면 장단점과 추천을 함께 적고 사용자가 고르게 한다. 무조건 동의하지 말고 근거 있는 의견을 낸다.
- 확인은 직접 한다. 확인하지 못한 것은 못 했다고 쓴다. 화면을 바꿨으면 전체 화면을 직접 보고 원작과 비교한 뒤 보여 준다.
- 이미 정해진 것(`HANDOVER.md` 5번)은 다시 묻지 않는다.
- 새로 정해진 것과 다음 사람이 알아야 할 사실은 `private/HANDOVER.md`나 해당 노트에 바로 적는다. 대화가 끝나면 노트만 남는다.
