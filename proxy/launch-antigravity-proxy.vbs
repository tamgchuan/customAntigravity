Option Explicit

Const PROXY_URL = "http://127.0.0.1:7890"
Const NO_PROXY_LIST = "localhost,127.0.0.1,::1"
Const BYPASS_LIST = "localhost;127.0.0.1;::1"
Dim sh, env, extraArgs, i, arg, forceRestart, cmd, rc
Dim EXE_PATH, PS_SCRIPT
Set sh = CreateObject("WScript.Shell")

' Resolve paths dynamically so this launcher works for any user/machine
EXE_PATH = sh.ExpandEnvironmentStrings("%LOCALAPPDATA%\Programs\antigravity\Antigravity.exe")
PS_SCRIPT = sh.ExpandEnvironmentStrings("%USERPROFILE%\.gemini\antigravity\ensure-flclash-gemini.ps1")

' 0. Parse arguments (support --restart / -restart to force cold restart)
extraArgs = ""
forceRestart = False
For i = 0 To WScript.Arguments.Count - 1
    arg = WScript.Arguments(i)
    If LCase(arg) = "--restart" Or LCase(arg) = "-restart" Then
        forceRestart = True
    Else
        extraArgs = extraArgs & " """ & arg & """"
    End If
Next

' If main Antigravity process is already running, wake it via single-instance mechanism
If (Not forceRestart) And IsAntigravityMainRunning() Then
    sh.Run """" & EXE_PATH & """" & extraArgs, 1, False
    ' Wake the desktop pet along with Antigravity
    On Error Resume Next
    sh.Run "schtasks /Run /TN ""AntigravityPetLauncher""", 0, False
    On Error GoTo 0
    WScript.Quit 0
End If

' 1. Ensure FlClash is running and a verified Gemini node is ready before opening Antigravity
rc = sh.Run("powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File """ & PS_SCRIPT & """", 0, True)
If rc <> 0 Then
    WScript.Quit rc
End If

' 2. Clean up existing processes on forced restart (or stray language_server on cold start)
If forceRestart Then
    sh.Run "taskkill /F /T /IM Antigravity.exe", 0, True
    sh.Run "taskkill /F /IM language_server.exe", 0, True
    WScript.Sleep 500
Else
    sh.Run "taskkill /F /IM language_server.exe", 0, True
End If

' 3. Inject process-scoped proxy environment variables (no global pollution)
Set env = sh.Environment("PROCESS")
env("HTTP_PROXY") = PROXY_URL
env("HTTPS_PROXY") = PROXY_URL
env("NO_PROXY") = NO_PROXY_LIST

' 4. Launch Antigravity after verified Gemini node is ready
cmd = """" & EXE_PATH & """ --remote-debugging-port=0 --proxy-server=" & PROXY_URL & " --proxy-bypass-list=""" & BYPASS_LIST & """" & extraArgs
sh.Run cmd, 1, False

' Launch the desktop pet along with Antigravity
On Error Resume Next
sh.Run "schtasks /Run /TN ""AntigravityPetLauncher""", 0, False
On Error GoTo 0

' 5. Remove proxy env vars before starting the background self-healing watcher
On Error Resume Next
env.Remove("HTTP_PROXY")
env.Remove("HTTPS_PROXY")
env.Remove("NO_PROXY")
On Error GoTo 0
sh.Run "powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File """ & PS_SCRIPT & """ -Watch", 0, False

Function IsAntigravityMainRunning()
    Dim wmi, procs, proc, cl
    IsAntigravityMainRunning = False
    Set wmi = GetObject("winmgmts:\\.\root\cimv2")
    Set procs = wmi.ExecQuery("SELECT ProcessId, CommandLine FROM Win32_Process WHERE Name = 'Antigravity.exe'")
    For Each proc In procs
        If IsNull(proc.CommandLine) Then
            cl = ""
        Else
            cl = CStr(proc.CommandLine)
        End If
        If InStr(1, cl, "--type=", vbTextCompare) = 0 And InStr(1, cl, "--import=", vbTextCompare) = 0 Then
            IsAntigravityMainRunning = True
            Exit Function
        End If
    Next
End Function
