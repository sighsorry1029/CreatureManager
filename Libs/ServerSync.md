# ServerSync 고정본

CreatureManager는 Valheim 1.0.32용 공통 수정본 `valheim-1.0.32-r2`의 `lib/net48/ServerSync.dll`을 사용한다. 2026-12-17에 기존 `valheim-1.0.7-r1`을 교체했다.

| 항목 | 값 |
| --- | --- |
| 원본 소스 | [blaxxun-boop/ServerSync, c57c2aa](https://github.com/blaxxun-boop/ServerSync/tree/c57c2aa54e07cdcc7630d6068699ea781622323e) |
| 수정본 출처 | `%USERPROFILE%\.codex\references\valheim\integrations\serversync\versions\valheim-1.0.32-r2`의 `manifest.json`과 `source-changes.diff` |
| 라이선스 | [MIT-0](ServerSync.LICENSE.txt) |
| DLL SHA-256 | `B4228FF5275B02FB5EF3E939FB798B10E4178F84C565CEE6DC0373731A653F72` |

[컴파일](../CreatureManager.csproj)은 이 폴더의 DLL을 참조하고 [ILRepack](../ILRepack.targets)은 출력 폴더에 복사된 `Libs\ServerSync.dll`을 내장한다. 게임에는 최종 `CreatureManager.dll`만 설치한다. 빌드 시 전역 자료를 조회하거나 DLL을 다시 패치하지 않는다.

일반 접속에서 임시 버퍼가 PlayFab 작업 큐를 만들지 않도록 개선했다. `SendConfigsAfterLoginV2`는 여러 r2 내장본이 함께 로드될 때 보류한 메시지를 마지막 설정 전송 뒤에 한 번 내보낸다. 다른 모드에 남은 r1 사본은 자체적으로 큐를 생성할 수 있다. 기존 설정 키, 잠금, 버전 검사, `YamlBundle`과 `LocalizationBundle`의 전송 형식은 유지한다.

## 반복 접속 검사

PowerShell 7에서 프로젝트 루트를 기준으로 실행한다. Valheim Test Manager와 공통 수정본의 검증용 호스트 소스가 필요하다. 기준본을 갱신할 때는 새 manifest와 DLL, 검사 스크립트의 고정 해시를 함께 검토한다.

~~~powershell
dotnet build CreatureManager.csproj -c Debug -p:DeployToGame=true
.\GameTest\ServerSync\Run.ps1 -Cycles 3
~~~

[검사](../GameTest/ServerSync/Run.ps1)는 빌드된 플러그인을 그대로 사용한다. 격리된 전용 서버에만 Greyling AI 설정을 넣고 같은 월드에 새 클라이언트로 반복 접속한다. 설정 수신, AI 정의 로드, RPC 왕복, 퇴장 후 연결 수와 작업 큐 개수를 검사한다. `GameTest\logs\<실행 ID>\queue.json`에 측정값을 기록한다. 온라인 인증과 PlayFab 실접속은 검사에 포함하지 않는다.
