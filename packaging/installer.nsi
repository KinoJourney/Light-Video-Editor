Unicode true
!include "MUI2.nsh"
!include "x64.nsh"
Name "Light Video Editor"
OutFile "..\artifacts\LightVideoEditor-Setup.exe"
InstallDir "$LOCALAPPDATA\Programs\Light Video Editor"
RequestExecutionLevel user
SetCompressor /SOLID zlib
!define LVE_VERSION "0.3.0"
BrandingText "Light Video Editor ${LVE_VERSION}"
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
  File "..\artifacts\app\Light.PluginApi.dll"
  File "..\artifacts\app\ffmpeg.exe"
  File "..\artifacts\app\ffprobe.exe"
  File "..\artifacts\app\libmpv-2.dll"
  File "..\artifacts\app\LICENSE"
  File "..\artifacts\app\LGPL-2.1.txt"
  File "..\artifacts\app\ThirdParty.txt"
  SetOutPath "$INSTDIR\Plugins"
  File "..\artifacts\app\Plugins\SlowMotion.lve.dll"
  File "..\artifacts\app\Plugins\FastMotion.lve.dll"
  File "..\artifacts\app\Plugins\Transitions.lve.dll"
  File "..\artifacts\app\Plugins\TransitionPack.lve.dll"
  File "..\artifacts\app\Plugins\Effects.lve.dll"
  SetOutPath "$INSTDIR"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortcut "$SMPROGRAMS\Light Video Editor.lnk" "$INSTDIR\LightVideoEditor.exe"
  WriteRegStr HKCU "${ENTRY}" "DisplayName" "Light Video Editor"
  WriteRegStr HKCU "${ENTRY}" "DisplayVersion" "${LVE_VERSION}"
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
  Delete "$INSTDIR\Light.PluginApi.dll"
  Delete "$INSTDIR\Plugins\SlowMotion.lve.dll"
  Delete "$INSTDIR\Plugins\FastMotion.lve.dll"
  Delete "$INSTDIR\Plugins\Transitions.lve.dll"
  Delete "$INSTDIR\Plugins\TransitionPack.lve.dll"
  Delete "$INSTDIR\Plugins\Effects.lve.dll"
  RMDir "$INSTDIR\Plugins"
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
