param([string]$Culture = 'ro-RO')
$ErrorActionPreference = 'Stop'
try {
  Add-Type -AssemblyName System.Speech
  $recognizers = [System.Speech.Recognition.SpeechRecognitionEngine]::InstalledRecognizers()
  $info = $recognizers | Where-Object { $_.Culture.Name -eq $Culture } | Select-Object -First 1
  if (-not $info) { $info = $recognizers | Where-Object { $_.Culture.TwoLetterISOLanguageName -eq $Culture.Substring(0,2) } | Select-Object -First 1 }
  if (-not $info) { throw "Recognizerul $Culture nu este instalat." }
  $engine = New-Object System.Speech.Recognition.SpeechRecognitionEngine($info)
  $engine.SetInputToDefaultAudioDevice()
  $engine.LoadGrammar((New-Object System.Speech.Recognition.DictationGrammar))
  $result = $engine.Recognize()
  if ($result) { [Console]::OutputEncoding = [System.Text.Encoding]::UTF8; Write-Output $result.Text }
  $engine.Dispose()
  exit 0
} catch { [Console]::Error.WriteLine($_.Exception.Message); exit 1 }
