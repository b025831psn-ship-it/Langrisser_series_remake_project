# 랑그릿사 드라마틱 에디션 리메이크

세가 새턴판 랑그릿사 드라마틱 에디션(T-2507G)을 분석하고 고치기 위한 도구입니다.
게임 데이터는 들어 있지 않으며, 직접 보유한 디스크 이미지가 필요합니다.

## 사용법

Python 3, numpy, Pillow가 필요하고, 음성을 변환할 때는 ffmpeg도 필요합니다.

```sh
python3 tools/disc.py verify  "Track 1.bin"                 # 섹터 체크섬 검사
python3 tools/disc.py extract "Track 1.bin" files           # 파일 꺼내기
python3 tools/extract.py files extracted                    # 대사, 맵, 그림, 수치 추출
python3 tools/events.py files extracted/events             # 이벤트 대본
python3 tools/disc.py voices  "Track 1.bin" extracted/voice --xa "Track 2.bin"
```

- `tools/lgcomp.py`: 게임 전용 압축 형식의 풀기와 다시 압축하기
- `tools/lgdata.py`: 데이터 파일 읽기
- `tools/events.py`: 이벤트 대본 읽기
- `docs/FORMATS.md`: 파일 형식 정리

## PC판 (`pc/`)

Godot 4.8(.NET)과 .NET SDK 10이 필요합니다. 게임 데이터는 저장소에 없으므로 먼저 변환합니다.

```sh
python3 tools/pcdata.py files pc/data ART_DIR       # ART_DIR: 리마스터 그림, 번역, 소리(저장소에 없음)
python3 tools/pcunits.py pc/data/original UNITS_DIR pc/data/units   # PC 정발판 유닛 도트(없으면 새턴판 도트로 나옴)
python3 tools/pcmovies.py MOVIES_DIR SOUND_DIR pc/data/movies   # 영상(NN_이름.mp4)을 고도가 읽는 Ogg Theora로 변환. ffmpeg 필요, 없으면 영상 없이 진행
dotnet test pc/Rules.Tests                           # 규칙 검사
LANG_GAMES="폴더 0 80" dotnet test pc/Rules.Tests --filter GamesForTheOriginal   # 시나리오 1을 80판 두어 적기
LANG_GAMES="폴더 0 2 1 92" dotnet test pc/Rules.Tests --filter GamesForTheOriginal   # 시나리오 1~92를 두 판씩
python3 tools/verify/check_game.py 폴더/*.txt -o pc/data/golden/games.json.gz    # 원작에서 같은 판을 돌려 비교하고 남기기
cd pc/Game && dotnet build && godot --path .         # 실행
python3 tools/pcpack.py OUT.zip 1                   # 윈도우용으로 묶기. 1: 소리를 넣을 시나리오
```

1편은 규칙과 자료까지 있고 화면은 아직 없습니다. `pcdata.py -1`이 자료를 `pc/data/lang1`에 만들며, 검사하는 법은 [docs/LANG1.md](docs/LANG1.md)에 있습니다.

- `pc/Rules`: 게임 규칙(두 편 공통). Godot을 쓰지 않는 C#이라 엔진을 바꿔도 그대로 쓸 수 있습니다.
- `pc/Game`: 화면과 조작. `StageView`가 HD-2D, `SaturnView`가 새턴판 화면이고 같은 `MapScene`을 보여 줍니다. HD-2D 무대(`pc/data/stages/mapNN`: 모양 `scene.json`, 설명 `info.json`, 그림 `.webp`)는 따로 넣습니다. 무대의 빛, 물, 도트 셰이더는 `pc/Game/look`에 있습니다.
- 규칙은 일어난 일을 `Show` 기록으로 차례로 내보내고, `Director`가 화면과 소리로 옮깁니다. `PlayerTurn`은 플레이어의 명령을 받습니다.
- `-- --script "start; cell 20,32; shot a.png; quit"`로 사람 없이 조작하고 화면을 저장할 수 있습니다. `auto 3 FOLDER`는 시나리오를 끝까지 진행합니다. 명령 목록은 `ScriptPlayer.cs`에 있습니다. 자동 진행에서는 영상을 건너뛰며, 뒤에 `--movies`를 붙이면 보여 줍니다. 그래픽 카드가 없으면 뒤에 `--plain`을 붙여 화질을 낮춥니다.
- 버그 찾기: `dotnet run -c Release --project pc/Rules.Fuzz -- 2000`은 화면 없이 무작위 게임을 2,000판 하고 규칙이 깨진 곳을 적습니다. `godot --headless --path pc/Game res://monkey.tscn -- --plain 번호 4000`은 실제 게임에서 마우스와 키보드를 4,000번 마구 누르고, 이상하면 `PROBLEM` 줄을 적습니다. 번호가 같으면 거의 같은 순서로 누릅니다.
- 시나리오를 화면에서 끝까지 자동으로 돌리기: `dotnet build -p:Optimize=true pc/Game` 뒤에 `tools/tour.sh 결과폴더 "2 3 4" "1 2"`는 2, 3, 4번 시나리오를 번호 1과 2로 한 판씩 하고, 새로 나온 장면마다 사진을 찍어 아홉 장씩 `sheet*.jpg`로 모읍니다. 멈춤, 오류, 그림이 없는 연출이 있거나 이기지 못한 판에는 `!`가 붙습니다. xvfb와 Python(Pillow)이 필요합니다.
