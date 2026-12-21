# Nijiiro Score Mod

[English README](README.md)

Steam판 **태고의 달인 쿵딱! 원더풀 페스티벌**용 니지이로 배점 모드.

# 패치 노트

## v1.0.2 변경 사항

### 버그 수정
- 결과 화면의 애니메이션을 건너뛸 때 스코어가 두 번 표시되던 문제 수정. 기존 다국어 스코어 라벨을 유지하고, 게임 자체의 점수 표시 기능으로 니지이로 점수를 표시.

## v1.0.1 변경 사항

### 기능 추가
- 곡 선택창에서, 난이도별 니지이로 최고기록의 스코어 랭크 아이콘을 왕관 아래에 표시.

### 버그 수정
- 연주 중 스코어 랭크 아이콘이 일시정지 메뉴 위에 표시되던 문제 수정. 일시정지 중에는 랭크 애니메이션도 정지.
- 왕관을 획득한 결과 화면에서 스코어 랭크 아이콘의 크기와 투명도가 왕관 등장 애니메이션에 맞춰 변하도록 수정.



## 요구사항

[BepInEx 6 (IL2CPP)](https://docs.bepinex.dev/master/articles/user_guide/installation/unity_il2cpp.html)

## 설치 및 실행

1. BepInEx를 설치한 상태에서 게임을 한 번 실행해 interop 어셈블리를 생성.
2. 배포 DLL을 `BepInEx/plugins/NijiiroScoreMod/`에 복사. 업데이트 시 이전 DLL을 교체하고 JSON 기록 파일은 보관.

설정 파일은 `BepInEx/config/com.RF.NijiiroScore.cfg`에 생성. 새 설정 파일이 없고 이전 설정 파일이 한 개 있으면 기존 설정을 가져옴.


## 인게임 구현

### 공통 사항
- 난이도 선택 창 - 연주 옵션 창에서 기본/진타/니지이로 연주 옵션을 변경 가능.

  ![연주 옵션의 니지이로 스코어 설정](docs/images/play-options.png)

- 기본·진타·니지이로는 각각의 독립된 점수 기록을 사용. 왕관 기록은 세 스코어 모두가 공통으로 공유.
- 곡 선택 창의 개별 곡 마이 베스트 대시보드는 선택한 점수 모드를 고정 표시.
- 난이도 선택창에서는 해당 모드의 최고점과 세부 내역 표시.
- 연주 중 마이 베스트 경신 팝업은 선택한 점수 모드의 기존 최고기록과 비교.

### 니지이로 스코어 모드
- 니지이로 점수체계는 오프라인, 1인 연주에서만 적용 가능.
- 니지이로 모드에서 곡 선택창의 동더히로바 대시보드 표시.
- 곡 선택 창의 개별 곡 마이 베스트 대시보드에 스코어 랭크 아이콘도 표시.

  ![곡 선택창의 오니·우라 대시보드와 마이 베스트 랭크](docs/images/song-selection.png)

- 중앙 곡 카드에서 랭크를 달성한 난이도는 1P 왕관 바로 아래에 같은 크기의 스코어 랭크 아이콘을 표시. 로컬 2인 플레이에서는 해당 자리를 2P 왕관에 사용.
- 난이도 선택창에서 베스트 스코어 세부 내역에 스코어 랭크 아이콘 표시.

  ![난이도 선택창의 최고점 상세 내역과 랭크](docs/images/difficulty-selection.png)

- 니지이로 연주 중 스코어 랭크 아이콘 표시.

  ![니지이로 연주 중 스코어 랭크 아이콘](docs/images/gameplay.png)

- 플레이 결과 창에서 기존의 왕관 아이콘 사이즈를 축소, 동일한 사이즈로 스코어 랭크도 표시.

  ![플레이 결과창의 왕관과 스코어 랭크](docs/images/results.png)

- 스코어 옵션의 니지이로 이름과 설명은 게임 언어에 맞춰 표시.

### 니지이로 스코어 모드: 배점과 기록
- 니지이로에서는 얼쑤에 노트 단가를 계산하여 적용하고, 좋다는 단가의 절반을 10점 단위로 내림. 작은 노트와 큰 노트의 단가는 동일.
- `SingleHitBigNotes`가 켜져 있으면 큰 음표를 한쪽 입력으로 처리 가능(스코어 모드:니지이로에서만 적용).
- 점수가 붙는 연타·풍선·쿠스다마 타격은 타당 100점. 콤보·고고타임·풍선 완파 가산점은 0점.
- 노트 단가와 랭크 기준점은 채보에서 추정하며, 노란 연타는 초당 17타를 기준으로 계산. 값에 오류가 있는 곡은 `BepInEx/plugins/NijiiroScoreMod/note-scores.json`으로 직접 지정 가능. 난이도 키는 `Easy`, `Normal`, `Hard`, `Oni`, `Ura`.
- 풍선·쿠스다마의 예상 타수는 요구 타수와 시간으로 추정한 타수 중 작은 값. 시간 기준 타수는 입력 시간에 12분의 1박을 더하고 25ms로 나눈 뒤 반올림. 
- 랭크 아이콘의 기준은 기준점의 50·60·70·80·90·95·100%. 곡 선택창과 마이 베스트, 연주 화면, 결과창에 표시.


## 저장 데이터 관리
- 니지이로 최고점은 `BepInEx/plugins/NijiiroScoreMod/nijiiro-best-scores-v1.json`에 저장. 모드는 TekaTeka 커스텀 곡을 포함해 곡·난이도별 RF 왕관 하나를 공유.
- 업데이트 후 곡 선택창에 들어가면 예전 니지이로 왕관이 더 높을 경우 해당 RF 슬롯으로 이관. 같은 곡 ID의 슬롯이 여러 개면 해당 난이도의 플레이 기록이 있는 슬롯이 하나일 때 그 슬롯을 우선 사용. 그다음 기본 슬롯이 하나인 경우 해당 슬롯에 이관. 대상을 특정할 수 없는 기록은 이관 보류.
- 오니·우라 랭크와 100만 점 달성 수는 니지이로 점수 기준. 왕관은 RF 공용 기록에서 집계. 집계 결과는 `BepInEx/plugins/NijiiroScoreMod/latest-records.json`에 저장.


## 설정

| 섹션 | 키 | 기본값 | 기능 |
| --- | --- | --- | --- |
| Scoring | `EnableNijiiro` | `false` | 인게임 스코어 선택값 저장 |
| Scoring | `SingleHitBigNotes` | `true` | 니지이로 연주의 큰 음표를 한쪽 입력으로 처리 |
| Rank | `ShowDuringPlay` | `true` | 연주 중 랭크 딱지 표시 |
| Dashboard | `Enabled` | `true` | 곡 선택에 랭크·왕관 대시보드 표시 |
| Diagnostics | `LogEndCounters` | `true` | 점수 및 타격 집계를 `BepInEx/LogOutput.log`에 기록 |


### TnTRFMod와 함께 사용할 때

아래 니지이로 옵션을 켰다면 게임 설치 폴더의 `TnTRFMod/config.toml`에서 대응하는 `[General]` 옵션을 `false`로 설정한 뒤 게임을 다시 실행.

| Nijiiro Score Mod에서 활성화 | TnTRFMod에서 비활성화 | 이유 |
| --- | --- | --- |
| `[Scoring] SingleHitBigNotes = true` | `EnableBetterBigHitPatch = false` | 큰 음표를 한쪽 입력으로 처리하는 동작이 겹침. TnTRFMod 쪽을 끄면 니지이로 연주에서만 적용. |
| `[Rank] ShowDuringPlay = true` | `EnableScoreRankIcon = false` | 두 모드가 연주 중 랭크 아이콘을 동시에 표시할 수 있음. |

`[Dashboard] Enabled`는 곡 선택창 대시보드 설정입니다. TnTRFMod의 연주 중 명중률 패널(`EnableHitStatsPanelPatch`)은 두 옵션과 별개로 함께 사용 가능.

## 소스에서 빌드

저장소 루트에서 PowerShell과 .NET 6 SDK 사용. `GameDir`에 `BepInEx/core`와 `BepInEx/interop`가 있는 게임 설치 경로를 지정.

```powershell
.\Build.ps1 -GameDir 'C:\path\to\Taiko no Tatsujin Rhythm Festival' -Version 1.0.2
```

위 명령의 결과물은 `builds/v1.0.2/NijiiroScoreMod-v1.0.2.dll`에 저장. `-Version`을 생략하면 새 체크아웃에서는 `src/NijiiroScoreMod.csproj`의 버전을 사용. 보관된 최신 빌드가 그 버전 이상이면 빌드의 패치 번호를 올려 저장. 필요한 UI 이미지는 소스에 포함되며, 게임 및 BepInEx 어셈블리는 로컬 설치본을 참조.

## 저장소 구조

- [src/](src/) C# 소스와 프로젝트 파일
- [src/Resources/](src/Resources/) DLL에 포함되는 UI 이미지
- [docs/images/](docs/images/) README에 표시되는 스크린샷


## AI 활용 안내
본 프로젝트는 생성형 AI(OpenAI Codex)의 도움을 받아 개발되었음.
