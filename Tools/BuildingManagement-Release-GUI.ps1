[CmdletBinding()]
param([string]$RepoPath)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
$tools=Split-Path -Parent $MyInvocation.MyCommand.Path
$engine=Join-Path $tools 'BuildingManagement-Release.ps1'
$repo=if($RepoPath){$RepoPath}else{(Resolve-Path (Join-Path $tools '..')).Path}
$form=New-Object Windows.Forms.Form
$form.Text='BuildingManagement | Release Center';$form.Size=New-Object Drawing.Size(980,760);$form.MinimumSize=New-Object Drawing.Size(900,680);$form.StartPosition='CenterScreen';$form.BackColor=[Drawing.Color]::FromArgb(14,22,38);$form.ForeColor=[Drawing.Color]::White;$form.Font=New-Object Drawing.Font('Segoe UI',9)
$header=New-Object Windows.Forms.Panel;$header.Dock='Top';$header.Height=112;$header.BackColor=[Drawing.Color]::FromArgb(22,36,59);$form.Controls.Add($header)
$brand=New-Object Windows.Forms.Label;$brand.Text='BUILDING MANAGEMENT';$brand.Font=New-Object Drawing.Font('Segoe UI Semibold',20);$brand.ForeColor=[Drawing.Color]::White;$brand.AutoSize=$true;$brand.Location=New-Object Drawing.Point(26,18);$header.Controls.Add($brand)
$sub=New-Object Windows.Forms.Label;$sub.Text='RELEASE CENTER   |   MAIN BRANCH   |   CI + CODEQL GATED';$sub.ForeColor=[Drawing.Color]::FromArgb(117,190,255);$sub.AutoSize=$true;$sub.Location=New-Object Drawing.Point(29,62);$header.Controls.Add($sub)
$repoLabel=New-Object Windows.Forms.Label;$repoLabel.Text='Repository: alaa5366/BuildingManagement-MVC';$repoLabel.ForeColor=[Drawing.Color]::FromArgb(190,204,222);$repoLabel.AutoSize=$true;$repoLabel.Location=New-Object Drawing.Point(29,85);$header.Controls.Add($repoLabel)
$layout=New-Object Windows.Forms.TableLayoutPanel;$layout.Dock='Fill';$layout.Padding=New-Object Windows.Forms.Padding(22,18,22,14);$layout.ColumnCount=2;$layout.RowCount=2
$layout.ColumnStyles.Add((New-Object Windows.Forms.ColumnStyle([Windows.Forms.SizeType]::Percent,56)));$layout.ColumnStyles.Add((New-Object Windows.Forms.ColumnStyle([Windows.Forms.SizeType]::Percent,44)))
$layout.RowStyles.Add((New-Object Windows.Forms.RowStyle([Windows.Forms.SizeType]::Absolute,310)));$layout.RowStyles.Add((New-Object Windows.Forms.RowStyle([Windows.Forms.SizeType]::Percent,100)));$form.Controls.Add($layout)
function Make-Label($t,$s,$c){$l=New-Object Windows.Forms.Label;$l.Text=$t;$l.Font=New-Object Drawing.Font('Segoe UI Semibold',$s);$l.ForeColor=$c;$l.AutoSize=$true;return $l}
$actions=New-Object Windows.Forms.FlowLayoutPanel;$actions.Dock='Fill';$actions.WrapContents=$true;$actions.AutoScroll=$true;$actions.BackColor=[Drawing.Color]::FromArgb(14,22,38);$layout.Controls.Add($actions,0,0)
$right=New-Object Windows.Forms.Panel;$right.Dock='Fill';$right.BackColor=[Drawing.Color]::FromArgb(22,36,59);$right.Padding=New-Object Windows.Forms.Padding(16);$layout.Controls.Add($right,1,0)
$logPanel=New-Object Windows.Forms.Panel;$logPanel.Dock='Fill';$logPanel.BackColor=[Drawing.Color]::FromArgb(22,36,59);$logPanel.Padding=New-Object Windows.Forms.Padding(14);$layout.Controls.Add($logPanel,0,1);$layout.SetColumnSpan($logPanel,2)
$actions.Controls.Add((Make-Label 'Choose a release task' 15 ([Drawing.Color]::White)))
$script:log=New-Object Windows.Forms.TextBox;$script:log.Multiline=$true;$script:log.ReadOnly=$true;$script:log.ScrollBars='Vertical';$script:log.Dock='Fill';$script:log.BackColor=[Drawing.Color]::FromArgb(9,15,27);$script:log.ForeColor=[Drawing.Color]::FromArgb(202,220,239);$script:log.Font=New-Object Drawing.Font('Consolas',9);$logPanel.Controls.Add($script:log)
$logTitle=Make-Label 'LIVE ACTIVITY' 12 ([Drawing.Color]::White);$logTitle.Dock='Top';$logTitle.Height=28;$logPanel.Controls.Add($logTitle)
$state=Make-Label 'READY' 16 ([Drawing.Color]::FromArgb(91,210,158));$state.Location=New-Object Drawing.Point(16,18);$right.Controls.Add($state)
$desc=New-Object Windows.Forms.Label;$desc.Text='Select an operation. Publishing is blocked unless the exact main commit passes CI and CodeQL.';$desc.Location=New-Object Drawing.Point(16,54);$desc.Size=New-Object Drawing.Size(350,75);$desc.ForeColor=[Drawing.Color]::FromArgb(190,204,222);$right.Controls.Add($desc)
$progress=New-Object Windows.Forms.ProgressBar;$progress.Location=New-Object Drawing.Point(16,142);$progress.Size=New-Object Drawing.Size(350,18);$progress.Style='Marquee';$progress.Visible=$false;$right.Controls.Add($progress)
$script:busy=$false
function Add-Log([string]$line){if($script:log.InvokeRequired){$script:log.BeginInvoke([Action[string]]{param($x) Add-Log $x},$line)|Out-Null}else{$script:log.AppendText($line+[Environment]::NewLine)}}
function Start-Task([string]$action,[string]$title,[bool]$publish){
 if($script:busy){return}
 if($publish){$answer=[Windows.Forms.MessageBox]::Show("You are about to start: $title"+[Environment]::NewLine+[Environment]::NewLine+'The release script verifies CI and CodeQL for the exact main commit first. Continue?','Confirm production release',[Windows.Forms.MessageBoxButtons]::YesNo,[Windows.Forms.MessageBoxIcon]::Warning);if($answer -ne [Windows.Forms.DialogResult]::Yes){return}}
 $script:busy=$true;$state.Text='RUNNING';$state.ForeColor=[Drawing.Color]::FromArgb(255,195,92);$progress.Visible=$true
 Add-Log '';Add-Log ('='*72);Add-Log ('START  '+$title);Add-Log ('Time   '+(Get-Date -Format 'yyyy-MM-dd HH:mm:ss'))
 $exe=Get-Command pwsh.exe -ErrorAction SilentlyContinue;if(!$exe){$exe=Get-Command powershell.exe -ErrorAction Stop}
 $psi=New-Object Diagnostics.ProcessStartInfo;$psi.FileName=$exe.Source;$psi.Arguments='-NoLogo -NoProfile -ExecutionPolicy Bypass -File "'+$engine+'" -RepoPath "'+$repo+'" -Action "'+$action+'" -NoPause';$psi.UseShellExecute=$false;$psi.CreateNoWindow=$true;$psi.RedirectStandardOutput=$true;$psi.RedirectStandardError=$true;$psi.RedirectStandardInput=$true
 $p=New-Object Diagnostics.Process;$p.StartInfo=$psi;$p.EnableRaisingEvents=$true
 $p.add_OutputDataReceived({if($null -ne $_.Data){Add-Log $_.Data}});$p.add_ErrorDataReceived({if($null -ne $_.Data){Add-Log ('ERROR  '+$_.Data)}})
 $p.add_Exited({$code=$p.ExitCode;$form.BeginInvoke([Action]{$script:busy=$false;$progress.Visible=$false;if($code -eq 0){$state.Text='COMPLETED';$state.ForeColor=[Drawing.Color]::FromArgb(91,210,158);Add-Log 'RESULT: Process completed successfully.'}else{$state.Text='FAILED';$state.ForeColor=[Drawing.Color]::FromArgb(255,112,112);Add-Log ('RESULT: Process exited with code '+$code)}})|Out-Null})
 try{$null=$p.Start();$p.BeginOutputReadLine();$p.BeginErrorReadLine();$p.StandardInput.WriteLine('YES');$p.StandardInput.Close()}catch{$script:busy=$false;$progress.Visible=$false;$state.Text='ERROR';Add-Log $_.Exception.Message}
}
$items=@(
 @('FULL RELEASE','Web + Mobile API + Android APK + iOS IPA + CI','Full',$true,'#176B58'),
 @('ANDROID APK','Build, sign and publish Android','Android',$true,'#245A87'),
 @('iOS IPA','Build and publish unsigned iOS IPA','iOS',$true,'#51458A'),
 @('WEB + API','Publish website and hosted Mobile API','Web',$true,'#245A87'),
 @('TESTS & SECURITY','CI, tests, coverage, security and platform builds','Tests',$false,'#475569'),
 @('PIPELINE STATUS','Recent GitHub Actions workflow runs','Status',$false,'#475569'),
 @('DOWNLOAD IPA','Download latest successful iOS artifact','DownloadIPA',$false,'#475569'),
 @('DOWNLOAD APK','Download latest successful Android artifact','DownloadAPK',$false,'#475569')
)
foreach($item in $items){$b=New-Object Windows.Forms.Button;$b.Text=$item[0]+[Environment]::NewLine+$item[1];$b.Tag=$item;$b.Size=New-Object Drawing.Size(238,88);$b.Margin=New-Object Windows.Forms.Padding(5,9,5,3);$b.FlatStyle='Flat';$b.FlatAppearance.BorderSize=0;$b.BackColor=[Drawing.ColorTranslator]::FromHtml($item[4]);$b.ForeColor=[Drawing.Color]::White;$b.Font=New-Object Drawing.Font('Segoe UI Semibold',9);$b.TextAlign='MiddleLeft';$b.Padding=New-Object Windows.Forms.Padding(12,0,4,0);$b.Add_Click({$x=$this.Tag;Start-Task $x[2] $x[0] ([bool]$x[3])});$actions.Controls.Add($b)}
$site=New-Object Windows.Forms.Button;$site.Text='OPEN LIVE WEBSITE';$site.Location=New-Object Drawing.Point(16,190);$site.Size=New-Object Drawing.Size(350,42);$site.FlatStyle='Flat';$site.BackColor=[Drawing.Color]::FromArgb(35,51,75);$site.ForeColor=[Drawing.Color]::White;$site.FlatAppearance.BorderColor=[Drawing.Color]::FromArgb(75,105,140);$right.Controls.Add($site);$site.Add_Click({Start-Process 'https://building-management.runasp.net/'})
$note=New-Object Windows.Forms.Label;$note.Text="Safety rules"+[Environment]::NewLine+'• main branch only'+[Environment]::NewLine+'• CI + CodeQL must pass'+[Environment]::NewLine+'• Web/API deploy together'+[Environment]::NewLine+'• No production database migration'+[Environment]::NewLine+[Environment]::NewLine+'Downloads: ReleaseDownloads';$note.Location=New-Object Drawing.Point(16,250);$note.Size=New-Object Drawing.Size(350,160);$note.ForeColor=[Drawing.Color]::FromArgb(190,204,222);$right.Controls.Add($note)
$footer=New-Object Windows.Forms.Label;$footer.Text='BuildingManagement Release Center  •  GitHub Actions';$footer.Dock='Bottom';$footer.Height=25;$footer.TextAlign='MiddleRight';$footer.ForeColor=[Drawing.Color]::FromArgb(125,148,176);$form.Controls.Add($footer)
[void]$form.ShowDialog()
