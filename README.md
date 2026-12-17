# FM PhysioLab

**Football Manager 27 부상 종류별 발생률 · 회복 기간 조절 툴**

FM27의 부상 136종 하나하나에 대해 발생 확률과 회복 기간을 % 단위로 조절합니다.
"부상이 너무 잦다", "십자인대만 좀 덜 끊어졌으면" 싶을 때 쓰세요.

**[⬇ 최신 버전 다운로드](../../releases/latest)**

![메인 화면](docs/images/main.png)

## 주요 기능

- **부상 136종 개별 조절**
  - 게임에 나오는 한국어 부상 이름 그대로 표시됩니다 (감기, 전방 십자 인대 파열, 햄스트링 염좌 …).
  - 발생 확률은 0–2000%, 회복 기간은 5–1000% 범위입니다.
- **100% = 게임 원래 값**
  - 50% = 절반, 200% = 두 배입니다.
  - 발생률 0%는 그 부상이 아예 생기지 않는다는 뜻입니다.
- **세 단계로 겹쳐서 조절**
  - 전체, 분류(단기 / 중기 / 장기), 부상 종류별로 따로 정할 수 있습니다.
  - 최종 값 = 전체 × 분류 × 종류별입니다. 예를 들어 전체 80% × 장기 50%이면 장기 부상은 원래의 40%만 발생합니다.
- **신체 부위별 보기**
  - 선수 그림에서 무릎, 허벅지 등을 누르면 그 부위 부상만 모아서 보여줍니다.
  - 부상 이름 검색과 "변경 항목만" 보기도 됩니다.
- **회복 기간 조절**
  - 바꾼 값에 맞춰 회복 일수가 어떻게 바뀌는지 바로 보여줍니다 (예: 180–360일 → 144–288일).
- **게임을 켠 채로 반영**
  - "설정 적용"을 누르면 1초 안에 적용됩니다.
  - 창을 닫아도 설정은 유지됩니다.
- **프리셋**
  - 게임 기본값, 부상 조금 적게, 부상 적게, 부상 거의 없음, 부상 많게, 장기 부상 줄이기, 빠른 회복, 현실적

| 신체 부위별 | 회복 기간 · 장기 부상 |
|---|---|
| ![신체 부위별](docs/images/body-region.png) | ![회복 기간](docs/images/duration.png) |

## 필요한 것

- Football Manager 27 (Steam, 64비트 Windows 10 / 11)
- [BepInEx 6 IL2CPP](https://builds.bepinex.dev/projects/bepinex_be). 6.0.0-be.793에서 만들고 시험했습니다.
  - 게임 폴더에 `BepInEx\core`가 있으면 이미 설치된 것입니다.
- .NET 등 다른 프로그램은 필요 없습니다. `FM PhysioLab.exe`에 다 들어 있습니다.

## 설치

1. [릴리스](../../releases/latest)에서 `FM-PhysioLab-v*.zip`을 받습니다.
2. 압축 파일을 FM27 게임 폴더(fm.exe가 있는 곳)에 그대로 풉니다.
   - 게임 폴더는 Steam 라이브러리 → FM27 오른쪽 클릭 → 관리 → 로컬 파일 보기로 열 수 있습니다.
   ```
   Football Manager 27\FM PhysioLab.exe
   Football Manager 27\BepInEx\plugins\FM27InjuryTuner\FM27.InjuryTuner.dll
   ```
3. 게임을 실행해 세이브를 한 번 불러옵니다. 이때 부상 목록이 만들어집니다.
4. `FM PhysioLab.exe`를 실행합니다.

## 알아두실 점

- 게임 코드나 게임 파일은 고치지 않습니다. 게임이 켜져 있는 동안 메모리에 있는 부상 데이터 값만 바꿉니다.
- 값을 바꾸기 전에 엔진 구조와 부상 데이터 136개를 모두 검사합니다. 하나라도 맞지 않으면 아무것도 바꾸지 않습니다.
  - 게임 업데이트로 구조가 바뀌면 창에 "엔진 구조 불일치"가 표시되고 원래 게임대로 돌아갑니다.
- 이미 걸려 있는 부상에는 영향이 없습니다. 새로 생기는 부상부터 적용됩니다.
- 처음 실행할 때 "Windows의 PC 보호" 창이 뜰 수 있습니다. 서명하지 않은 개인 제작 프로그램이라 뜨는 것이니 **추가 정보 → 실행**을 누르세요.
- 게임 메모리 값을 바꾸는 방식이라 일부 백신이 오진할 수 있습니다.
- 혼자 하는 커리어용입니다. 온라인(멀티플레이) 게임에서는 쓰지 않는 것을 권합니다.
- 처음 쓰실 때는 세이브를 백업해 두세요.
- **제거 방법**
  1. 창의 톱니바퀴에서 "부상 조정 사용"을 끕니다.
  2. 게임에서 세이브를 불러와 한 번 저장합니다.
  3. `FM PhysioLab.exe`, `BepInEx\plugins\FM27InjuryTuner`, `BepInEx\config\fm27.injurytuner.*`를 지웁니다.

설정 파일 형식, 문제 해결, 동작 원리 등 자세한 내용은 [상세 설명서](docs/상세-설명서.md)에 있습니다.

## 직접 빌드하기

필요한 것: [.NET 8 SDK](https://dotnet.microsoft.com/download), BepInEx가 설치된 FM27

```powershell
.\build.ps1                                   # 게임이 Steam 기본 위치에 있을 때
.\build.ps1 -FM27Dir "D:\SteamLibrary\steamapps\common\Football Manager 27"
```

`out\` 폴더에 플러그인 DLL, `FM PhysioLab.exe`, 릴리스용 zip이 만들어집니다.

| 폴더 | 내용 |
|---|---|
| `src/FM27InjuryTuner` | BepInEx 플러그인 (게임 안에서 부상 데이터 값을 바꿈, net6.0) |
| `src/FM27InjuryEditor` | 설정 창 `FM PhysioLab.exe` (WinForms, net8.0, 단일 파일) |
| `dist` | zip에 함께 들어가는 설치 안내문 |

플러그인은 게임 폴더의 BepInEx DLL을 참조해 빌드합니다. 이 DLL들은 저장소에 들어 있지 않습니다.

## 라이선스

[MIT](LICENSE)

Sports Interactive / SEGA와 관계없는 개인 제작 비공식 툴입니다. 사용에 따른 책임은 사용자에게 있습니다.
Football Manager는 Sports Interactive와 SEGA의 상표입니다. [BepInEx](https://github.com/BepInEx/BepInEx) 위에서 동작합니다.
