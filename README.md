# MicMini2S-Status

<img src="src/transmitter.png" width="96" alt="위젯 아이콘">

DJI Mic Mini 2S 송신기의 배터리를 Windows 작업 표시줄에서 바로 확인하는 위젯입니다.

모바일 수신기를 휴대폰에 꽂으면 DJI Mimo 앱에서 송신기 배터리를 볼 수 있지만, PC에 꽂으면 확인할 방법이 없습니다. 이 앱은 수신기가 USB로 보내는 상태 정보를 읽어 그 빈자리를 채웁니다.

## 표시하는 정보

- 송신기별 배터리 잔량과 충전 여부 (최대 2대)
- 마우스를 올리면 배터리 단계, 노이즈 캔슬링, 로우컷 상태
- 송신기 꺼짐, 수신기 없음, 드라이버 필요 같은 연결 상태

수신기는 배터리를 7단계로만 알려 줍니다. 화면의 퍼센트(100, 85, 70, 55, 40, 20, 5)는 단계를 환산한 추정치입니다.

## 요구 사항

- Windows 10 x64 (개발과 확인에 사용한 환경)
- .NET 8 SDK
- DJI 모바일 수신기 (USB ID `2CA3:4011`)

## 실행

```powershell
dotnet build src -c Release
.\src\bin\Release\net8.0-windows\MicMiniStatus.exe
```

처음 실행해서 「드라이버 필요」가 보이면 위젯을 오른쪽 클릭하고 **드라이버 설치**를 누르세요. 관리자 권한이 필요합니다.

- 위젯을 좌우로 끌면 위치를 옮길 수 있고, 옮긴 위치는 저장됩니다.
- 종료하려면 위젯을 오른쪽 클릭하고 **종료**를 누르세요.

## 드라이버

배터리 정보가 나오는 USB 인터페이스(`MI_06`)에는 Windows가 기본으로 연결하는 드라이버가 없습니다. 이 앱은 Windows에 내장된 WinUSB 드라이버를 `MI_06`에만 연결하며, 마이크 오디오 드라이버는 바꾸지 않습니다.

되돌리려면 장치 관리자의 「범용 직렬 버스 장치」에서 `Wireless Mic Rx`를 제거하세요.

## 참고한 프로젝트

수신기의 통신 형식은 아래 프로젝트의 공개 자료를 참고했습니다.

- [ShadowBitBasher/DJI-Mic-Control](https://github.com/ShadowBitBasher/DJI-Mic-Control)
- [usokawa/dji-mic-mo](https://github.com/usokawa/dji-mic-mo)
- [hogancv/dji-mic-mini-monitor](https://github.com/hogancv/dji-mic-mini-monitor)

## 안내

DJI와 관련 없는 비공식 프로젝트입니다. 공개되지 않은 통신 형식을 사용하므로 수신기 펌웨어가 업데이트되면 동작하지 않을 수 있습니다.
