Unicode true
!include "MUI2.nsh"
!include "FileFunc.nsh"

Name "CA05 - Mở Rộng"
OutFile "deliver\CA05-MoRong-Setup.exe"
InstallDir "$PROGRAMFILES64\CA05 - Mo Rong"
InstallDirRegKey HKLM "Software\CA05" "InstallDir"
RequestExecutionLevel admin
SetCompressor /SOLID lzma
SetCompressorDictSize 64

!define MUI_ABORTWARNING
!define MUI_ICON "src\app.ico"
!define MUI_UNICON "src\app.ico"
!define MUI_FINISHPAGE_RUN "$INSTDIR\CA05.exe"
!define MUI_FINISHPAGE_RUN_TEXT "Chạy CA05 - Mở Rộng ngay"
!define MUI_WELCOMEPAGE_TITLE "Cài đặt CA05 - Mở Rộng"
!define MUI_WELCOMEPAGE_TEXT "Phần mềm kiểm tra máy tính CA05 - Mở Rộng.$\r$\n$\r$\nNhấn Tiếp tục để cài đặt. Bộ cài tự chứa .NET runtime, không cần cài thêm gì."
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "Vietnamese"
!insertmacro MUI_LANGUAGE "English"

VIProductVersion "3.0.2.0"
VIAddVersionKey "ProductName" "CA05 - Mở Rộng"
VIAddVersionKey "CompanyName" "Nguyễn Chí Công"
VIAddVersionKey "LegalCopyright" "© 2026 Nguyễn Chí Công"
VIAddVersionKey "FileDescription" "CA05 - Mở Rộng - Bộ cài đặt"
VIAddVersionKey "FileVersion" "3.0.2.0"

Section "CA05" SecMain
  SetOutPath "$INSTDIR"
  File /r "dist\CA05\*.*"
  Delete "$INSTDIR\CA05.portable"
  Delete "$INSTDIR\CA05.pdb"

  CreateDirectory "$SMPROGRAMS\CA05 - Mở Rộng"
  CreateShortcut "$SMPROGRAMS\CA05 - Mở Rộng\CA05 - Mở Rộng.lnk" "$INSTDIR\CA05.exe" "" "$INSTDIR\CA05.exe" 0
  CreateShortcut "$SMPROGRAMS\CA05 - Mở Rộng\Gỡ cài đặt.lnk" "$INSTDIR\uninstall.exe"
  CreateShortcut "$DESKTOP\CA05 - Mở Rộng.lnk" "$INSTDIR\CA05.exe" "" "$INSTDIR\CA05.exe" 0

  WriteRegStr HKLM "Software\CA05" "InstallDir" "$INSTDIR"
  WriteRegStr HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\CA05" "DisplayName" "CA05 - Mở Rộng"
  WriteRegStr HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\CA05" "DisplayVersion" "3.0.2"
  WriteRegStr HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\CA05" "Publisher" "Nguyễn Chí Công"
  WriteRegStr HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\CA05" "DisplayIcon" "$INSTDIR\CA05.exe"
  WriteRegStr HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\CA05" "UninstallString" "$INSTDIR\uninstall.exe"
  WriteRegDWORD HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\CA05" "NoModify" 1
  WriteRegDWORD HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\CA05" "NoRepair" 1

  WriteUninstaller "$INSTDIR\uninstall.exe"
SectionEnd

Section "Uninstall"
  Delete "$DESKTOP\CA05 - Mở Rộng.lnk"
  RMDir /r "$SMPROGRAMS\CA05 - Mở Rộng"
  RMDir /r "$INSTDIR"
  DeleteRegKey HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\CA05"
  DeleteRegKey HKLM "Software\CA05"
SectionEnd
