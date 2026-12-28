<#
    Works the installed Cafeteria app like a cashier (Windows UI Automation; the names are the x:Name of the controls), for
    update-smoke.ps1: signs in and sells one product. The sale is made by the installed program in this PC's real encrypted
    database, not by test code.
#>
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes

function Find-Ui($Root, [string]$Id) {
    $byId = [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::AutomationIdProperty, $Id)
    $Root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $byId)
}

function Get-UiText($Root, [string]$Id) {
    $element = Find-Ui $Root $Id
    if ($element) { [string]$element.Current.Name } else { '' }
}

function Set-UiText($Element, [string]$Text) {
    $Element.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($Text)
}

function Invoke-Ui($Element) {
    $Element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
}

# Every text on the window, for the log when something is not as expected.
function Get-UiTexts($Root) {
    $texts = [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)
    (@($Root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $texts) | ForEach-Object { $_.Current.Name } | Where-Object { $_ }) | Select-Object -First 60) -join ' | '
}

# The value of $Look as soon as it is there. A screen that is being rebuilt can fail a look: the next one counts.
function Wait-Ui([scriptblock]$Look, [int]$Seconds, [string]$What, $Window) {
    $deadline = (Get-Date).AddSeconds($Seconds)
    while ($true) {
        $value = try { & $Look } catch { $null }
        if ($value) { return $value }
        if ((Get-Date) -gt $deadline) {
            $shown = try { Get-UiTexts $Window } catch { "(no window: $($_.Exception.Message))" }
            throw "FAILED: not within $Seconds s: $What. On the screen: $shown"
        }
        Start-Sleep -Milliseconds 500
    }
}

function Get-AppWindow([System.Diagnostics.Process]$Process) {
    $byProcess = [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ProcessIdProperty, $Process.Id)
    Wait-Ui {
        $window = [System.Windows.Automation.AutomationElement]::RootElement.FindFirst([System.Windows.Automation.TreeScope]::Children, $byProcess)
        if ($window -and (Find-Ui $window 'PasswordBox')) { $window }
    } 90 "the login screen of $($Process.ProcessName)" $null
}

# Signs in; the window with the cashier page, the product loaded.
function Enter-Cafeteria([System.Diagnostics.Process]$Process, [string]$User, [string]$Password, [string]$Product) {
    $window = Get-AppWindow $Process
    Set-UiText (Find-Ui $window 'UsernameBox') $User
    Set-UiText (Find-Ui $window 'PasswordBox') $Password
    Invoke-Ui (Find-Ui $window 'SubmitButton')
    [void](Wait-Ui { Find-ProductTile $window $Product } 120 "signed in, the product $Product is on the cashier page" $window)
    $window
}

# The product's tile: its button says "Add <product>, <price>".
function Find-ProductTile($Window, [string]$Product) {
    $buttons = [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)
    $Window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $buttons) | Where-Object { $_.Current.Name -match "^(Add|إضافة) .*$Product" } | Select-Object -First 1
}

# Sells one piece, paid in cash, and waits until the sale card says $Says about the sale and the server; its text.
function Invoke-CafeteriaSale($Window, [string]$Product, [string]$Says) {
    $tile = Wait-Ui { Find-ProductTile $Window $Product } 30 "the product $Product" $Window
    Invoke-Ui $tile
    $charge = Wait-Ui { $button = Find-Ui $Window 'ChargeButton'; if ($button -and $button.Current.IsEnabled) { $button } } 30 'the order can be paid' $Window
    Invoke-Ui $charge
    Wait-Ui { $text = Get-UiText $Window 'SaleSyncText'; if ($text -match $Says) { $text } } 90 "the sale card says '$Says'" $Window
}
