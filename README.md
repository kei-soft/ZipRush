<div align="center">

<img src="docs/logo.png" width="96" alt="ZipRush">

# ZipRush

**모든 CPU 코어를 한꺼번에 써서 빠르게 압축하고 푸는 Windows 압축 프로그램**

![License](https://img.shields.io/badge/license-MIT-blue)
![Platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D6)
![.NET](https://img.shields.io/badge/.NET-9-512BD4)
![UI](https://img.shields.io/badge/UI-WPF-5C2D91)

[**다운로드 · 소개 페이지**](https://keisoft.kr/ziprush/)

</div>

> **English** — ZipRush is a multi-threaded zip / tar.zst archiver for Windows 10/11 built with WPF and .NET 9.
> It compresses every file on its own core, adds Explorer right-click actions, supports AES-256 encrypted zips,
> and never leaves a half-written archive behind. Download: <https://keisoft.kr/ziprush/> · License: MIT.

![ZipRush 메인 화면](docs/screenshot-main.png)

---

## 목차

- [특징](#특징)
- [속도 예시](#속도-예시)
- [설치](#설치)
- [사용법](#사용법)
- [zip과 tar.zst](#zip과-tarzst)
- [어떻게 만들었나](#어떻게-만들었나)
- [소스에서 빌드하기](#소스에서-빌드하기)
- [프로젝트 구조](#프로젝트-구조)
- [알려진 한계](#알려진-한계)
- [자주 묻는 질문](#자주-묻는-질문)
- [사용한 라이브러리](#사용한-라이브러리)
- [라이선스](#라이선스)

## 특징

| | |
|---|---|
| **병렬 압축** | zip은 파일마다, tar.zst는 4MB 블록마다 나눠 여러 코어가 동시에 압축합니다. |
| **탐색기 우클릭** | 파일·폴더를 우클릭해 바로 zip으로 압축하고, 압축 파일은 우클릭으로 바로 풉니다. 여러 파일을 골라도 zip 하나로 묶입니다. |
| **미리 보기** | 압축을 풀지 않고 폴더 트리와 파일 목록을 보고, 이름으로 검색하고, 파일을 더블클릭해 열 수 있습니다. |
| **일부만 풀기** | 목록에서 고른 파일·폴더만 풉니다. |
| **암호 zip** | AES-256으로 암호화한 zip을 만들고 풉니다. |
| **끌어다 놓기** | 창에 파일을 놓으면 압축하고, 압축 파일을 놓으면 내용을 엽니다. |
| **취소 가능** | 압축·풀기를 언제든 취소할 수 있고, 취소하거나 실패하면 만들다 만 파일은 지워집니다. |
| **안전한 풀기** | 풀 위치 밖으로 나가는 경로(zip slip)를 막고, Windows에서 못 쓰는 이름은 `_`로 바꿔 풉니다. |
| **한국어 UI** | 화면과 오류 메시지가 모두 한국어입니다. |

## 속도 예시

`node_modules`가 들어 있는 ECharts 프로젝트 폴더로 **이 개발 PC에서 한 번 측정한 값**입니다. 다른 프로그램과의 비교가 아니며, 사양과 디스크에 따라 달라집니다.

| 항목 | 결과 |
|---|---|
| 대상 | 파일 21,245개 · 폴더 3,427개 · 331MB |
| zip 압축 (수준 5) | 82MB, **약 2.7초** |
| 풀기 | **약 9.5초** |
| 검증 | 풀어낸 21,245개 파일이 원본과 모두 동일 (MD5 비교) |

작은 파일이 아주 많은 폴더에서 차이가 크게 느껴집니다.

## 설치

1. **<https://keisoft.kr/ziprush/>** 에서 `ZipRush-Setup.msi`를 받습니다.
2. 실행해서 설치합니다. **현재 사용자 전용이라 관리자 권한이 필요 없습니다.**
3. 기능 선택 화면에서 "탐색기 우클릭 메뉴"와 "zip / zst 파일을 ZipRush로 열기"를 켜거나 끌 수 있습니다.
4. 마지막 화면의 체크박스를 켜 두면 Windows 설정이 열립니다. 거기서 `.zip`을 ZipRush로 한 번만 선택하세요.

> **SmartScreen 경고** — 설치 파일에 코드 서명 인증서가 없어서 Windows가 "알 수 없는 게시자" 경고를 보여 줄 수 있습니다. "추가 정보 → 실행"으로 진행하면 됩니다.
>
> **기본 앱 설정** — Windows 10/11은 보안상 프로그램이 스스로 기본 앱이 되는 것을 막습니다. 그래서 설정 화면에서 직접 한 번 골라야 하며, ZipRush 창 위의 안내 줄에서도 같은 화면을 열 수 있습니다.

제거는 **설정 → 앱 → 설치된 앱**에서 ZipRush를 지우면 됩니다. 우클릭 메뉴와 파일 연결 정보도 함께 사라집니다.

## 사용법

### 탐색기 우클릭 메뉴

Windows 11에서는 "추가 옵션 표시"를 눌러야 보일 수 있습니다.

| 대상 | 메뉴 | 동작 |
|---|---|---|
| 파일 · 폴더 | ZipRush로 압축 (zip) | 묻지 않고 바로 같은 위치에 zip 생성. 이름이 겹치면 `(1)`을 붙임 |
| 파일 · 폴더 | ZipRush로 압축 설정... | 형식, 압축 수준, 암호를 고르는 창을 먼저 띄움 |
| zip · zst | ZipRush로 열기 | ZipRush 창에서 내용을 봄 |
| zip · zst | ZipRush로 압축파일 이름 폴더에 풀기 | `abc.zip` → 같은 위치의 `abc` 폴더에 풀기 |
| zip · zst | ZipRush로 여기에 풀기 | 압축 파일이 있는 폴더에 바로 풀기 (겹치는 파일이 있으면 먼저 확인) |

### ZipRush 창

| 버튼 | 동작 |
|---|---|
| **열기** | 압축 파일을 골라 내용을 봅니다. |
| **풀기** | 목록에서 고른 항목(없으면 전체)을 풉니다. |
| **압축** | 파일 또는 폴더를 골라 압축 설정 창을 엽니다. |
| **검사** | 풀지 않고 끝까지 읽어 손상 여부를 확인합니다. |

위쪽 검색 칸에 이름을 입력하면 압축 파일 전체에서 파일을 찾습니다.

![압축 설정 창](docs/screenshot-compress.png)

### 명령줄 인자

우클릭 메뉴가 내부적으로 쓰는 인자이며, 직접 호출할 수도 있습니다.

```text
ZipRush.exe                      메인 창
ZipRush.exe <아카이브>            메인 창에서 열기
ZipRush.exe open <아카이브>       메인 창에서 열기
ZipRush.exe c  <경로>             바로 zip으로 압축 (여러 개가 동시에 오면 하나로 묶음)
ZipRush.exe cd <경로>             압축 설정 창을 거쳐 압축
ZipRush.exe x  <아카이브>         압축파일 이름 폴더에 풀기
ZipRush.exe xh <아카이브>         아카이브가 있는 폴더에 바로 풀기
ZipRush.exe setdefault           Windows 기본 앱 설정 화면 열기
```

## zip과 tar.zst

| | zip | tar.zst |
|---|---|---|
| 호환성 | Windows 탐색기와 거의 모든 프로그램에서 열림 | ZipRush 같은 지원 프로그램에서 열림 |
| 속도·용량 | 빠름 | zip보다 더 빠르고 작게 압축되는 경우가 많음 |
| 암호 | AES-256 지원 | 지원하지 않음 |
| 큰 파일 | 64MB 이상 파일이 있으면 자동으로 zip64 스트리밍(4GB 이상도 가능, 이때는 단일 스레드) | 크기 제한 없음, 계속 병렬 |

기본은 zip입니다. 큰 파일이 많은 폴더를 가장 빠르게 압축하려면 압축 설정에서 tar.zst를 고르세요.

## 어떻게 만들었나

압축 엔진은 [`src/Archive.cs`](src/Archive.cs) 한 파일이며 WPF에 의존하지 않습니다(테스트 프로젝트가 그대로 가져다 씁니다).

- **병렬 zip** — 파일마다 `DeflateStream`으로 따로 압축하는 작업을 코어 수의 2배까지 동시에 돌리고, 결과는 순서대로 zip 로컬 헤더와 중앙 디렉터리에 직접 씁니다. 압축 결과를 메모리에 두므로 큰 파일이 있으면 스트리밍 경로(SharpZipLib, zip64)로 자동 전환합니다.
- **병렬 tar.zst** — tar 스트림을 4MB 블록으로 잘라 블록마다 독립된 zstd 프레임으로 병렬 압축하고 순서대로 이어 붙입니다. zstd 프레임을 이어 붙인 것도 유효한 zstd 스트림이라 일반 해제기로 풀립니다. 블록 경계에서 중복 탐색이 끊겨 압축률이 약간 낮아집니다.
- **만들다 만 파일 방지** — `이름.part`로 만든 뒤 끝나면 이름을 바꿉니다. 실패하거나 취소하면 `.part`를 지웁니다.
- **풀기 안전장치** — 경로가 풀 위치 밖을 가리키면 거부하고(zip slip), `:` `?` 같은 문자·`CON` 같은 예약 이름은 바꿔 풀며(`:`를 그대로 두면 NTFS 숨은 스트림으로 써집니다), 인터넷에서 받은 압축 파일의 `Zone.Identifier` 표시는 풀린 파일에 이어 붙입니다.
- **압축 중 만나는 문제** — 다른 프로그램이 읽기를 허용한 파일은 담고, 독점해서 읽을 수 없는 파일은 건너뛰고 끝에 목록으로 알려 줍니다. 폴더 링크(정션·심볼릭 링크)는 따라가지 않아 순환 링크에서 끝없이 돌지 않습니다.
- **우클릭 다중 선택** — Explorer는 선택한 파일마다 프로세스를 따로 띄웁니다. 먼저 뜬 프로세스가 이름 있는 파이프로 나머지 경로를 잠깐 모아 zip 하나로 만듭니다.

## 소스에서 빌드하기

필요한 것: **Windows 10/11 x64**, **[.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0)**

```powershell
# 앱 빌드
dotnet build src/ZipRush.csproj -c Release

# 실행
src\bin\Release\net9.0-windows\ZipRush.exe

# 엔진 자동 테스트 (왕복·취소·사용 중 파일·링크 루프·이름 정리·zip slip 등)
dotnet run --project tests
```

### 설치 파일 만들기

```powershell
powershell -File installer\build.ps1
```

런타임을 포함한 단일 exe로 게시한 뒤 [WiX](https://wixtoolset.org/) 5.0.2(로컬 도구로 자동 설치)로 `installer\ZipRush-Setup.msi`와, ZipRush 아이콘이 박힌 `installer\ZipRush-Setup.exe`(부트스트래퍼)를 만듭니다. 처음에는 NuGet에서 도구를 내려받으므로 인터넷이 필요합니다.

버전은 [`src/ZipRush.csproj`](src/ZipRush.csproj)의 `<Version>` 한 곳에서만 관리하며, exe 파일 버전·화면의 버전 표시·설치 파일이 모두 이 값을 따릅니다.

## 프로젝트 구조

```text
ZipRush/
├─ src/                    WPF 앱과 압축 엔진
│  ├─ Archive.cs           압축 엔진 (WPF 비의존)
│  ├─ App.xaml(.cs)        진입점, 명령줄(우클릭 메뉴) 처리, 여러 파일 모으기
│  ├─ MainWindow.*         메인 창
│  ├─ CompressDialog.*     압축 설정 창
│  ├─ ProgressWindow.*     우클릭으로 실행했을 때의 진행 창
│  ├─ PasswordDialog.*     암호 입력 창
│  ├─ Models.cs            왼쪽 트리 노드·오른쪽 목록 행
│  ├─ Messages.cs          한국어 오류·알림 메시지
│  ├─ Defaults.cs          기본 앱 설정 도우미
│  └─ app.ico
├─ tests/                  엔진 자동 테스트 (콘솔 프로젝트)
├─ installer/              WiX 설치 파일 (MSI) + 부트스트래퍼 (exe)
│  ├─ Product.wxs          MSI: 설치 위치, 우클릭 메뉴, 파일 연결, 시작 메뉴
│  ├─ Bundle.wxs           setup.exe: 같은 MSI를 ZipRush 아이콘으로 감쌈
│  └─ build.ps1            전체 빌드 스크립트
└─ docs/                   README 이미지
```

## 알려진 한계

- zip에 64MB 이상 파일이 있으면 메모리를 아끼려고 단일 스레드로 압축합니다. 이때도 정상적으로 만들어지지만 속도는 tar.zst가 더 빠릅니다.
- 암호 zip은 병렬이 아니라서 더 느리고, 빈 폴더는 담기지 않습니다.
- tar.zst에는 암호를 걸 수 없습니다.
- 7z, rar 등 다른 형식은 지원하지 않습니다.
- 압축 파일 안의 파일을 추가·삭제하는 편집 기능은 없습니다.
- 설치 파일에 코드 서명이 없어 SmartScreen 경고가 뜰 수 있습니다.
- GPU는 사용하지 않습니다.

## 자주 묻는 질문

**GPU를 쓰면 더 빠르지 않나요?**
일반적인 압축 알고리즘(Deflate, LZMA, zstd)은 앞에서 처리한 데이터를 참조하는 순차 의존성이 커서 GPU에 잘 맞지 않습니다. GPU에서 돌리려면 데이터를 독립된 작은 블록으로 쪼개야 해서 압축률이 떨어지고, CPU와 GPU 사이 데이터 전송 시간도 듭니다. 디스크 읽기·쓰기가 병목인 일반적인 환경에서는 CPU 코어를 모두 쓰는 쪽이 현실적이어서 ZipRush는 CPU 병렬 처리에 집중합니다.

**왜 `.zip`을 더블클릭해도 ZipRush로 안 열리나요?**
Windows는 사용자가 직접 고른 기본 앱을 우선합니다. 설정 → 앱 → 기본 앱 → ZipRush에서 `.zip`을 한 번 선택해 주세요.

**풀린 파일 이름이 바뀌었어요.**
`:` `?` `*` 등 Windows에서 쓸 수 없는 문자나 `CON` 같은 예약 이름은 `_`로 바꿔 풉니다. 바뀐 이름은 풀기가 끝난 뒤 목록으로 알려 줍니다.

## 사용한 라이브러리

| 라이브러리 | 용도 | 라이선스 |
|---|---|---|
| [SharpZipLib](https://github.com/icsharpcode/SharpZipLib) | tar, 스트리밍 zip(zip64), AES 암호 zip, CRC32 | MIT |
| [ZstdSharp.Port](https://github.com/oleg-st/ZstdSharp) | zstd 압축·해제 | MIT |
| [WiX Toolset](https://wixtoolset.org/) | 설치 파일 제작 (빌드 도구, 앱에는 포함되지 않음) | MS-RL |

## 라이선스

[MIT](LICENSE) © 2026 kei-soft
