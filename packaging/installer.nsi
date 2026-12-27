Unicode true
!include "MUI2.nsh"
!include "x64.nsh"
Name "Light Video Editor"
OutFile "..\artifacts\LightVideoEditor-Setup.exe"
InstallDir "$LOCALAPPDATA\Programs\Light Video Editor"
RequestExecutionLevel user
SetCompressor /SOLID zlib
BrandingText "Light Video Editor 0.1.0"
!define MUI_ICON "..\src\editor.ico"
!define MUI_UNICON "..\src\editor.ico"
!define ENTRY "Software\Microsoft\Windows\CurrentVersion\Uninstall\LightVideoEditor"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "Russian"
!insertmacro MUI_LANGUAGE "English"

Function .onInit
  !insertmacro MUI_LANGDLL_DISPLAY
  ${IfNot} ${RunningX64}
    MessageBox MB_ICONSTOP "Windows x64 required."
    Abort
  ${EndIf}
FunctionEnd

Section
  SetShellVarContext current
  SetOutPath "$INSTDIR"
  File "..\artifacts\app\LightVideoEditor.exe"
  File "..\artifacts\app\ffmpeg.exe"
  File "..\artifacts\app\ffprobe.exe"
  File "..\artifacts\app\libmpv-2.dll"
  File "..\artifacts\app\LICENSE"
  File "..\artifacts\app\LGPL-2.1.txt"
  File "..\artifacts\app\ThirdParty.txt"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortcut "$SMPROGRAMS\Light Video Editor.lnk" "$INSTDIR\LightVideoEditor.exe"
  WriteRegStr HKCU "${ENTRY}" "DisplayName" "Light Video Editor"
  WriteRegStr HKCU "${ENTRY}" "DisplayVersion" "0.1.0"
  WriteRegStr HKCU "${ENTRY}" "DisplayIcon" "$INSTDIR\LightVideoEditor.exe"
  WriteRegStr HKCU "${ENTRY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${ENTRY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegDWORD HKCU "${ENTRY}" "NoModify" 1
  WriteRegDWORD HKCU "${ENTRY}" "NoRepair" 1
SectionEnd

Section "Uninstall"
  SetShellVarContext current
  Delete "$SMPROGRAMS\Light Video Editor.lnk"
  Delete "$INSTDIR\LightVideoEditor.exe"
  Delete "$INSTDIR\ffmpeg.exe"
  Delete "$INSTDIR\ffprobe.exe"
  Delete "$INSTDIR\libmpv-2.dll"
  Delete "$INSTDIR\LICENSE"
  Delete "$INSTDIR\LGPL-2.1.txt"
  Delete "$INSTDIR\ThirdParty.txt"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  DeleteRegKey HKCU "${ENTRY}"
SectionEnd
