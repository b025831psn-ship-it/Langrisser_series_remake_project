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
python3 tools/pcdata.py files pc/data STAGE_DIR     # STAGE_DIR: HD-2D 무대 자료(저장소에 없음)
dotnet test pc/Rules.Tests                           # 규칙 검사
cd pc/Game && dotnet build && godot --path .         # 실행
godot --headless --export-release "Windows Desktop" OUT/Langrisser2.exe   # 그 옆에 pc/data를 복사
```

- `pc/Rules`: 게임 규칙. Godot을 쓰지 않는 C#이라 엔진을 바꿔도 그대로 쓸 수 있습니다.
- `pc/Game`: 화면과 조작. `StageView`가 HD-2D, `SaturnView`가 새턴판 화면이고 같은 `Battlefield`를 보여 줍니다.
- `-- --script "cell 20,32; shot a.png; quit"`로 사람 없이 조작하고 화면을 저장할 수 있습니다.
