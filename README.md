# FANUC TP ↔ LS Converter (`ls2tp` / `tp2ls`)

FANUC 로봇(R-30iA / R-30iB 계열)의 Teach Pendant 바이너리 프로그램(`.tp`)과 ASCII 텍스트 리스팅(`.ls`) 간 양방향 변환기입니다.  
외부 라이브러리 의존성 없이 Node.js 기본 모듈만으로 동작합니다.

## LS vs TP 파일 차이점 요약

| 구분 | `.ls` (ASCII Listing) | `.tp` (Binary Teach Pendant) |
| --- | --- | --- |
| **형식** | 사람이 읽고 편집 가능한 평문 텍스트 | LZSS 압축(`0xFEEF0001`)된 바이너리 바이트코드 |
| **파일 크기** | 큼 (예: `job_injection.ls` = 12,538 bytes) | 작음 (예: `job_injection.tp` = 1,573 bytes, 약 8배 작음) |
| **구조** | `/PROG`, `/ATTR`, `/APPL`, `/MN`, `/POS`, `/END` | 헤더 + `0xFFFF` 섹션 1(ATTR 76B), 2(MN), 3(POS), 4(APPL) + `0xFFFF` |
| **명령어 표현** | 텍스트 구문 (`J P[1] 100% CNT50 ;`) | 길이 프리픽스(u16 BE) + 바이너리 오퍼코드(`0xFE`, `0x03`, `0x49` 등) |
| **위치 데이터 (`/POS`)** | 소수점 3자리 텍스트(mm, deg) | IEEE-754 32-bit Big-Endian float (Joint는 라디안 저장) + 4B CONFIG |
| **레지스터/I/O 주석** | 인라인 포함 (`R[160:ODER NUM(IN)]`) | **미포함** (별도 백업 파일 `numreg.vr`, `posreg.vr`, `sysvars.sv`, `summary.dg`에 저장) |
| **원본 파일명 (`FILE_NAME`)** | 8자로 잘림 (`GRIPPER_`) | 섹션 4(`LANG`)에 전체 이름 보존 (`GRIPPER_ON`) |

## Windows 데스크톱 앱 & 설치 마법사 (EXE)

`dist/` 폴더에 빌드된 네이티브 Windows 실행 파일이 포함되어 있습니다(Node.js 등 별도 런타임 불필요).

- **`dist/FanucTpLsConverter_Setup.exe`** — 5단계 한국어 Windows 설치 마법사
  - 설치 경로 지정 (기본 `%LocalAppData%\Programs\FanucTpLsConverter`, 관리자 권한 불필요)
  - 바탕 화면 / 시작 메뉴 바로 가기 생성
  - `.tp` 파일 탐색기 연결 및 Windows 제어판(앱 및 기능) 제거 프로그램(`Uninstall.exe`) 등록
- **`dist/FanucTpLsConverter.exe`** — 무설치 포터블 실행 파일
  - 드래그 앤 드롭 단일/다중 파일·폴더 일괄 변환 (`TP → LS`, `LS → TP`)
  - **저장 위치 설정 & 기억**: 기본 저장 폴더 지정 (`위치 설정`, `다운로드 폴더`, `원본 폴더로`, 설정 자동 유지)
  - **변환 결과 저장/다운로드**: 변환된 `.tp` / `.ls` 파일 목록에서 개별 다운로드(다른 이름으로 저장), 전체 지정 폴더 일괄 저장, 저장 폴더 탐색기 바로 열기 지원
  - 백업 폴더 주석(`numreg.vr`, `posreg.vr`, `sysvars.sv`, `summary.dg`) 자동 복원
  - 바이너리 헤더/속성/압축률 분석 및 `.ls` 코드 미리보기 탭 (`.ls` / `.tp` 즉시 다운로드 포함)
  - CLI 지원: `FanucTpLsConverter.exe --tp2ls <in> <out>`, `--ls2tp <in> <out>`, `--verify <dir>`
- **`docs/FANUC_TP_LS_Converter_사용설명서.pdf`** — 한국어 프로그램 사용설명서 (5페이지 PDF: 화면별 사용법, 저장/다운로드 가이드, `LS → TP` 컴파일 옵션 상세 해설, CLI 및 FAQ)

### 소스에서 다시 빌드하기

```powershell
node desktop/build.js
```

## 사용 방법 (Node.js CLI)

### 1. TP → LS 변환 (`bin/tp2ls.js`)

```powershell
# 단일 파일 변환
node bin/tp2ls.js "C:\path\to\backup\job_home.tp" ".\out\job_home.ls"

# 폴더 내 전체 .tp 파일 일괄 변환 (같은 폴더의 .vr/.sv/summary.dg 주석 자동 반영)
node bin/tp2ls.js "C:\path\to\backup" ".\out_ls"

# 주석 없이 .tp 단독 변환
node bin/tp2ls.js "input.tp" "output.ls" --no-auto-comments

# 별도 백업 폴더에서 주석 테이블 지정 로드
node bin/tp2ls.js "input.tp" "output.ls" --comments-dir "C:\path\to\backup"
```

### 2. LS → TP 변환 (`bin/ls2tp.js`)

```powershell
# 단일 파일 변환
node bin/ls2tp.js "C:\path\to\backup\job_home.ls" ".\out\job_home.tp"

# 폴더 내 전체 프로그램 .ls 파일 일괄 변환 (로그성 .ls 파일은 자동 건너뜀)
node bin/ls2tp.js "C:\path\to\backup" ".\out_tp"

# 비압축 RAW TP 바이너리 출력 (디버깅용)
node bin/ls2tp.js "input.ls" "output.raw.tp" --uncompressed
```

## JavaScript API

```js
const fs = require('fs');
const { tpToLs, lsToTp, loadCommentsFromDir } = require('./src');

// TP -> LS
const comments = loadCommentsFromDir('C:/path/to/backup');
const lsText = tpToLs(fs.readFileSync('job_home.tp'), { comments });

// LS -> TP
const tpBuf = lsToTp(fs.readFileSync('job_home.ls', 'utf8'));
fs.writeFileSync('job_home.tp', tpBuf);
```

## 검증 테스트

```powershell
node test/verify.js "C:\path\to\backup"
```

42개 실제 `(TP, LS)` 파일 쌍 기준:
- LZSS 압축/해제 일치율: **42/42 (100%)**
- `LS -> TP` Section 1 (ATTR 76바이트) 바이트 단위 일치율: **42/42 (100%)**
- `LS -> TP` Section 2 (MN 명령어 바이트코드) 바이트 단위 일치율: **2,202/2,202 (100%)**
- `LS -> TP` Section 3 (POS 좌표) 검증 통과: **134/134 (100%)**
- `TP -> LS -> TP` 왕복 명령어 바이트코드 일치율: **2,202/2,202 (100%)**
