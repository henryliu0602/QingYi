param([Parameter(Mandatory=$true)][string]$Directory)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Speech
$folder=(New-Item -ItemType Directory -Path $Directory -Force).FullName
$sentences=@(
    "Welcome to the future of technology.",
    "The weather is beautiful today.",
    "We need to find a better solution.",
    "A small robot can move through the forest and avoid obstacles without a human operator.",
    "The most important thing is to understand the problem. We should ask more questions before making a decision."
)
$synth=New-Object System.Speech.Synthesis.SpeechSynthesizer
try {
    $synth.SelectVoice("Microsoft Zira Desktop")
    $format=[System.Speech.AudioFormat.SpeechAudioFormatInfo]::new(16000,16,1)
    $number=0
    foreach($line in $sentences){
        $number++
        $out=Join-Path $folder "voice$number.wav"
        if(Test-Path -LiteralPath $out){throw "Select an empty test folder. File exists: $out"}
        $synth.SetOutputToWaveFile($out,$format)
        $synth.Speak($line)
        $synth.SetOutputToNull()
    }
} finally {
    $synth.Dispose()
}
