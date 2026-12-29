; Appelé par build.sh : makensis -DVERSION=x.y.z -DSOURCE=dossier -DOUTPUT=fichier.exe
Unicode true
!include "MUI2.nsh"
!include "x64.nsh"

Name "PilotePlus ${VERSION}"
OutFile "${OUTPUT}"
InstallDir "$PROGRAMFILES64\PilotePlus"
RequestExecutionLevel admin
SetCompressor /SOLID lzma
BrandingText "PilotePlus ${VERSION}"

VIProductVersion "${VERSION}.0"
VIAddVersionKey /LANG=0 "ProductName" "PilotePlus"
VIAddVersionKey /LANG=0 "ProductVersion" "${VERSION}"
VIAddVersionKey /LANG=0 "FileVersion" "${VERSION}"
VIAddVersionKey /LANG=0 "FileDescription" "Installation de PilotePlus ${VERSION}"
VIAddVersionKey /LANG=0 "LegalCopyright" ""

!define KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\PilotePlus"
!define MUI_ICON "..\src\PilotePlus\Assets\PilotePlus.ico"
!define MUI_UNICON "..\src\PilotePlus\Assets\PilotePlus.ico"
!define MUI_ABORTWARNING
!define MUI_FINISHPAGE_RUN "$INSTDIR\PilotePlus.exe"

; Pas de choix du dossier : la désinstallation efface ce dossier en entier.
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "French"
!insertmacro MUI_LANGUAGE "English"

LangString RUNNING ${LANG_FRENCH} "Fermez PilotePlus avant de continuer."
LangString RUNNING ${LANG_ENGLISH} "Close PilotePlus before continuing."
LangString NOT64 ${LANG_FRENCH} "PilotePlus nécessite Windows 10 ou 11 en 64 bits."
LangString NOT64 ${LANG_ENGLISH} "PilotePlus requires 64-bit Windows 10 or 11."

!macro RemoveOldFiles
  ; Demande à PilotePlus, peut-être réduit près de l'horloge, de se fermer lui-même.
  System::Call 'kernel32::OpenEventW(i 2, i 0, w "Local\PilotePlus.Quit") p .r0'
  ${If} $0 P<> 0
    System::Call 'kernel32::SetEvent(p r0)'
    System::Call 'kernel32::CloseHandle(p r0)'
  ${EndIf}
  ; Un programme en cours d'exécution ne peut pas être effacé : on lui laisse 10 secondes.
  StrCpy $1 0
  ${Do}
    ClearErrors
    Delete "$INSTDIR\PilotePlus.exe"
    ${IfNot} ${Errors}
    ${OrIf} $1 >= 20
      ${ExitDo}
    ${EndIf}
    IntOp $1 $1 + 1
    Sleep 500
  ${Loop}
  ${If} ${FileExists} "$INSTDIR\PilotePlus.exe"
    MessageBox MB_OK|MB_ICONEXCLAMATION "$(RUNNING)" /SD IDOK
    SetErrorLevel 2
    Abort "$(RUNNING)"
  ${EndIf}
  RMDir /r "$INSTDIR"
!macroend

Function .onInit
  ${IfNot} ${RunningX64}
    MessageBox MB_OK|MB_ICONSTOP "$(NOT64)" /SD IDOK
    Abort
  ${EndIf}
  StrCpy $INSTDIR "$PROGRAMFILES64\PilotePlus"
FunctionEnd

Section
  SetShellVarContext all
  SetRegView 64
  !insertmacro RemoveOldFiles
  SetOutPath "$INSTDIR"
  File /r "${SOURCE}\*.*"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortcut "$SMPROGRAMS\PilotePlus.lnk" "$INSTDIR\PilotePlus.exe"
  CreateShortcut "$DESKTOP\PilotePlus.lnk" "$INSTDIR\PilotePlus.exe"
  WriteRegStr HKLM "${KEY}" "DisplayName" "PilotePlus ${VERSION}"
  WriteRegStr HKLM "${KEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKLM "${KEY}" "Publisher" "PilotePlus"
  WriteRegStr HKLM "${KEY}" "DisplayIcon" "$INSTDIR\PilotePlus.exe"
  WriteRegStr HKLM "${KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKLM "${KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKLM "${KEY}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  WriteRegDWORD HKLM "${KEY}" "NoModify" 1
  WriteRegDWORD HKLM "${KEY}" "NoRepair" 1
SectionEnd

Section "Uninstall"
  SetShellVarContext all
  SetRegView 64
  StrCpy $INSTDIR "$PROGRAMFILES64\PilotePlus"
  ; Relance les services éventuellement mis en pause par le boost.
  ExecWait '"$INSTDIR\PilotePlus.exe" --stop-boost'
  !insertmacro RemoveOldFiles
  nsExec::Exec '"$SYSDIR\schtasks.exe" /delete /tn PilotePlus /f'
  Pop $0
  Delete "$SMPROGRAMS\PilotePlus.lnk"
  Delete "$DESKTOP\PilotePlus.lnk"
  DeleteRegKey HKLM "${KEY}"
  ; Les sauvegardes de pilotes (C:\ProgramData\PilotePlus) sont gardées volontairement.
SectionEnd
