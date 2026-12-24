// Rebuilds Data\apps.json, Data\tweaks.json and Data\appx.json from a WinUtil checkout.
// node import-winutil.js <winutil folder> <Data folder>
const fs = require('fs'), path = require('path');
const [, , src, out] = process.argv;
// WinUtil's JSON has raw line breaks inside strings.
const read = n => JSON.parse(fs.readFileSync(path.join(src, 'config', n + '.json'), 'utf8').replace(/^\uFEFF/, '')
  .replace(/"(?:[^"\\]|\\[\s\S])*"/g, s => s.replace(/\r?\n/g, '\\n').replace(/\t/g, '\\t')));
const write = (n, v) => fs.writeFileSync(path.join(out, n), JSON.stringify(v, null, 1) + '\n');

// ---- Apps. VPN, WARP and Tor clients are left out on purpose: they bypass DNS filters.
const skip = new Set(['mullvadvpn', 'mullvadbrowser', 'tailscale', 'netbird', 'OpenVPN', 'protonvpn', 'wireguard', 'CloudflareWARP', 'tor']);
const popular = ['chrome', 'firefox', 'brave', '7zip', 'vlc', 'discord', 'steam', 'spotify', 'notepadplus', 'libreoffice', 'zoom', 'whatsapp', 'obs', 'powertoys', 'sharex', 'everything', 'epicgames', 'vscode'];
const names = { Document: 'Documents', 'Pro Tools': 'Pro tools', 'Multimedia Tools': 'Photo, video and music', 'Microsoft Tools': 'Microsoft tools', 'Selfhosted Tools': 'Home server' };
const order = ['Browsers', 'Communications', 'Games', 'Photo, video and music', 'Documents', 'Utilities', 'Microsoft tools', 'Pro tools', 'Development', 'Home server'];
const apps = Object.entries(read('applications')).filter(([k, v]) => !skip.has(k) && v.winget && v.winget !== 'na')
  .map(([k, v]) => ({ id: k, name: v.content, note: v.description, category: names[v.category] ?? v.category, winget: v.winget, link: v.link, free: !!v.foss, popular: popular.includes(k) }))
  .sort((a, b) => order.indexOf(a.category) - order.indexOf(b.category) || a.name.localeCompare(b.name, 'en', { sensitivity: 'base' }));
write('apps.json', apps);

// ---- Windows apps. "junk" ones are ticked by default.
const junk = new Set(['Microsoft.WindowsFeedbackHub', 'Microsoft.GetHelp', 'Clipchamp.Clipchamp', 'Microsoft.MicrosoftOfficeHub', 'Microsoft.BingSearch', 'Microsoft.Windows.DevHome',
  'Microsoft.PowerAutomateDesktop', 'Microsoft.Copilot', 'Microsoft.BingNews', 'Microsoft.BingWeather', 'Microsoft.StartExperiencesApp', 'Microsoft.MicrosoftSolitaireCollection', 'Microsoft.ZuneVideo']);
write('appx.json', Object.values(read('appx')).map(v => ({ id: v.PackageId, name: v.Content, note: v.Description, store: v.StoreId ?? null, junk: junk.has(v.PackageId) }))
  .sort((a, b) => a.name.localeCompare(b.name)));

// ---- Tweaks. Registry values come from WinUtil; names, notes, grouping and undo rules are Duskbar's.
const T = read('tweaks'), tweaks = [];
const R = '<RemoveEntry>';
const add = (id, group, name, note, more = {}) => {
  const w = T[id] ?? {};
  const reg = (more.reg ?? (w.registry ?? []).map(r => ({ path: r.Path, name: r.Name, type: r.Type, value: r.Value, undo: r.OriginalValue, on: r.DefaultState === 'true' })))
    .map(r => ({ path: r.path, name: r.name, type: r.type ?? 'DWord', value: r.value === R ? null : String(r.value), undo: r.undo === R || r.undo == null ? null : String(r.undo), on: !!r.on }));
  const svc = more.svc ?? (w.service ?? []).map(s => ({ name: s.Name, start: s.StartupType, undo: s.OriginalType }));
  const { reg: _, svc: __, ...rest } = more;
  tweaks.push({ id, group, name, note, ...(reg.length ? { reg } : {}), ...(svc.length ? { svc } : {}), ...rest });
};
const reg = (p, name, value, undo = null, type = 'DWord', on = false) => ({ path: p, name, value, undo, type, on });
const W = 'Software\\Microsoft\\Windows\\CurrentVersion', P = 'HKLM:\\SOFTWARE\\Policies\\Microsoft';

add('WPFTweaksTelemetry', 'recommended', 'Stop Windows tracking', 'Turns off usage reports, ad ID, typing and speech data, and the services that send them.');
add('WPFTweaksActivity', 'recommended', 'Stop activity history', 'Windows no longer records and uploads which apps and files you open.');
add('WPFTweaksConsumerFeatures', 'recommended', 'Stop surprise app installs', 'Keeps Windows from adding promoted apps and games by itself.');
add('DefogWidgets', 'recommended', 'Turn off widgets', 'Closes the news and weather panel and the background processes behind it.', { reg: [reg(P + '\\Dsh', 'AllowNewsAndInterests', 0)], after: 'explorer' });
add('DefogEdgeBackground', 'recommended', 'Stop Edge running in the background', 'Edge no longer preloads at sign-in or stays open after you close it.', { reg: [reg(P + '\\Edge', 'StartupBoostEnabled', 0), reg(P + '\\Edge', 'BackgroundModeEnabled', 0)] });
add('DefogGameRecording', 'recommended', 'Turn off background game recording', 'Frees graphics power in games. Xbox Game Bar can no longer save clips.', { reg: [reg('HKCU:\\System\\GameConfigStore', 'GameDVR_Enabled', 0, 1), reg('HKCU:\\' + W + '\\GameDVR', 'AppCaptureEnabled', 0, 1)] });
add('DefogStartupDelay', 'recommended', 'Start apps without waiting', 'Removes the pause Windows adds before startup apps open.', { reg: [reg('HKCU:\\' + W + '\\Explorer\\Serialize', 'StartupDelayInMSec', 0)], after: 'signout' });
add('DefogWebSearch', 'recommended', 'Keep web results out of Start', 'Start searches only your PC, so results appear sooner.', { reg: [reg('HKCU:\\' + W + '\\Search', 'BingSearchEnabled', 0, 1)], after: 'explorer' });
add('DefogServices', 'recommended', 'Start fewer services', 'Offline maps and storage helpers start only when something needs them.', { svc: [{ name: 'MapsBroker', start: 'Manual', undo: 'Automatic' }, { name: 'StorSvc', start: 'Manual', undo: 'Automatic' }, { name: 'CscService', start: 'Disabled', undo: 'Manual' }] });
add('WPFTweaksDeliveryOptimization', 'recommended', 'Stop sharing updates with other PCs', 'Windows no longer uses your internet to upload updates to strangers.');
add('WPFTweaksPreventDeviceMetadataFromNetwork', 'recommended', 'Block device companion apps', 'Plugging in a monitor or mouse no longer installs its app.');
add('WPFTweaksWPBT', 'recommended', 'Block software from the PC maker', 'Stops programs built into the motherboard from installing themselves at startup.', { after: 'restart' });
add('WPFTweaksEndTaskOnTaskbar', 'recommended', 'Add End task to the taskbar', 'Right-click a frozen app on the taskbar to close it.');

add('WPFTweaksHiber', 'more', 'Turn off hibernation', 'Frees several GB on the Windows drive. Also turns off Fast Startup, so leave it on for laptops.', { apply: 'powercfg.exe /hibernate off', undo: 'powercfg.exe /hibernate on' });
add('WPFTweaksLocation', 'more', 'Turn off location', 'Maps, weather and the automatic time zone lose your position.');
add('WPFTweaksDisplay', 'more', 'Turn off animations', 'Windows and menus appear at once. Helps most on older PCs.', { reg: [...T.WPFTweaksDisplay.registry.filter(r => r.Name !== 'TaskbarMn' && r.Name !== 'KeyboardDelay').map(r => reg(r.Path, r.Name, r.Value, r.OriginalValue, r.Type)), reg('HKCU:\\Control Panel\\Desktop', 'UserPreferencesMask', '9012038010000000', '9E1E078012000000', 'Binary')], after: 'signout' });
add('WPFTweaksDisableBGapps', 'more', 'Stop Store apps in the background', 'Saves memory. Some apps stop sending notifications while closed.', { after: 'signout' });
add('WPFTweaksDisableExplorerAutoDiscovery', 'more', 'Open folders faster', 'File Explorer stops guessing a layout for each folder. Grouping by date in Downloads goes away.', { reg: [reg('HKCU:\\Software\\Classes\\Local Settings\\Software\\Microsoft\\Windows\\Shell\\Bags\\AllFolders\\Shell', 'FolderType', 'NotSpecified', null, 'String')], after: 'explorer' });
add('WPFTweaksRightClickMenu', 'more', 'Use the classic right-click menu', 'Shows every option at once, as in Windows 10.', { reg: [reg('HKCU:\\Software\\Classes\\CLSID\\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\\InprocServer32', '', '', null, 'String')], after: 'explorer' });
add('WPFTweaksRemoveHomeAndGallery', 'more', 'Hide Home and Gallery in File Explorer', 'File Explorer opens on This PC.', { after: 'explorer' });
add('WPFTweaksStorage', 'more', 'Turn off Storage Sense', 'Windows no longer deletes temporary files by itself.');
add('WPFTweaksBraveDebloat', 'more', 'Clean up Brave', 'Hides Rewards, Wallet, VPN, Leo AI, News and Talk, and stops usage reports.', { reg: T.WPFTweaksBraveDebloat.registry.filter(r => r.Name !== 'TorDisabled').map(r => reg(r.Path, r.Name, r.Value, null, r.Type)) });
add('WPFTweaksEdgeDebloat', 'more', 'Clean up Edge', 'Hides shopping, rewards, collections and suggestions, and stops usage reports.');

const prefs = [
  ['WPFToggleDarkMode', 'Dark mode', 'For Windows and apps.', { after: 'theme' }],
  ['WPFToggleShowExt', 'Show file extensions', 'Shows .exe, .png and so on. Makes fake files easier to spot.', { after: 'explorer' }],
  ['WPFToggleHiddenFiles', 'Show hidden files', 'In File Explorer.', { after: 'explorer' }],
  ['WPFToggleTaskbarAlignment', 'Center the taskbar icons', 'Off moves them to the left.', { after: 'explorer' }],
  ['WPFToggleTaskbarSearch', 'Search icon on the taskbar', null, { after: 'explorer' }],
  ['WPFToggleTaskView', 'Task View icon on the taskbar', null, { after: 'explorer' }],
  ['WPFToggleBatteryPercentage', 'Battery percentage', 'Next to the battery icon.', { after: 'explorer' }],
  ['WPFToggleStartMenuRecommendations', 'Recommended section in Start', 'Turning it off also turns off Spotlight on the lock screen.', { after: 'explorer' }],
  ['WPFToggleGameMode', 'Game Mode', 'Windows gives games priority.', {}],
  ['WPFToggleMouseAcceleration', 'Mouse acceleration', 'The pointer goes further when you move faster. Many players turn this off.', { after: 'mouse' }],
  ['WPFToggleWindowSnapping', 'Snap windows', 'Drag a window to an edge to resize it.', { after: 'signout' }],
  ['WPFToggleStickyKeys', 'Sticky Keys shortcut', 'Pressing Shift five times opens the Sticky Keys question.', { reg: [reg('HKCU:\\Control Panel\\Accessibility\\StickyKeys', 'Flags', '510', '506', 'String', true)], after: 'signout' }],
  ['WPFToggleNumLock', 'Num Lock at startup', null, {}],
  ['WPFToggleScrollbars', 'Always show scrollbars', null, {}],
  ['WPFToggleDisableLockscreen', 'Skip the lock screen', 'Goes straight to sign-in.', {}],
  ['WPFToggleLoginBlur', 'Blur the sign-in background', null, {}],
  ['WPFToggleHideSettingsHome', 'Home page in Settings', null, {}],
  ['WPFToggleNewOutlook', 'New Outlook', 'Off keeps the classic Outlook.', {}],
  ['WPFToggleVerboseLogon', 'Detailed startup messages', 'Shows what Windows is doing while it starts and shuts down.', {}],
  ['WPFToggleDetailedBSoD', 'Detailed crash screen', 'Shows the technical details when Windows crashes.', {}],
  ['WPFToggleLongPaths', 'Allow long file paths', 'More than 260 characters.', {}],
  ['WPFToggleStandbyFix', 'Stay online during sleep', 'For laptops with modern standby.', {}],
  ['WPFToggleS3Sleep', 'Use classic S3 sleep', 'Only if your PC supports it.', { after: 'restart' }],
];
for (const [id, name, note, more] of prefs) add(id, 'preference', name, note, more);

add('WPFTweaksSvcHostSplitting', 'advanced', 'Group Windows services together', 'Fewer processes and a little less memory, for PCs with 12 GB or less. Can upset Xbox services.', { reg: [reg('HKLM:\\SYSTEM\\CurrentControlSet\\Control', 'SvcHostSplitThresholdInKB', '@memoryKB', 3670016)], after: 'restart' });
add('WPFTweaksDisableSearchIndexing', 'advanced', 'Turn off search indexing', 'Less disk work on old hard drives, but searching for files gets much slower.');
add('WPFTweaksDisableNotifications', 'advanced', 'Turn off all notifications', 'Also removes the calendar from the taskbar.', { after: 'explorer' });
add('WPFTweaksIPv46', 'advanced', 'Prefer IPv4', 'Can help on networks where IPv6 is set up badly.', { after: 'restart' });
add('WPFTweaksTeredo', 'advanced', 'Turn off Teredo', 'An old IPv6 tunnel. A few games need it.', { after: 'restart' });
add('WPFTweaksDisableIPv6', 'advanced', 'Turn off IPv6', 'Only if you know your network does not need it.', { after: 'restart' });
add('WPFTweaksUTC', 'advanced', 'Keep the hardware clock in UTC', 'Fixes a wrong clock when you also start Linux on this PC.', { after: 'restart' });
add('DefogDriverApps', 'advanced', 'Block apps bundled with drivers', 'Stops Razer Synapse and similar apps from installing with a driver.', { reg: [reg('HKLM:\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Device Installer', 'DisableCoInstallers', 1, 0)] });
add('WPFTweaksReservedStorage', 'advanced', 'Turn off reserved storage', 'Frees 7 to 10 GB. Turn it back on before a big Windows upgrade.', { apply: 'dism /English /Online /Set-ReservedStorageState /State:Disabled', undo: 'dism /English /Online /Set-ReservedStorageState /State:Enabled' });
const action = (id, name, note, button, script, warn) => tweaks.push({ id, group: 'advanced', name, note, action: button, apply: script, ...(warn ? { warn } : {}) });
action('WPFTweaksWindowsAI', 'Remove Windows AI', 'Copilot, Recall and the AI parts of Notepad.', 'Remove', '#remove-ai', 'This removes Copilot and turns off Recall. To get Copilot back, install it from the Microsoft Store.');
action('WPFTweaksRemoveOneDrive', 'Remove OneDrive', 'Your files stay in the OneDrive folder.', 'Remove', '#remove-onedrive', 'OneDrive is uninstalled and stops syncing. Files marked "online only" are not on this PC, so download those first. Your Documents and Desktop may live inside the OneDrive folder.');
action('WPFTweaksRemoveEdge', 'Remove Microsoft Edge', 'Some Windows features open links only in Edge.', 'Remove', '#remove-edge', 'Install another browser first. This also deletes Edge bookmarks and saved passwords on this PC.');
action('WPFTweaksDisableBitLocker', 'Turn off BitLocker', 'Decrypts the Windows drive. This can take hours.', 'Turn off', '#bitlocker-off', 'Without encryption, anyone who takes this PC or its drive can read your files.');
action('WPFOOSUbutton', 'O&O ShutUp10++', 'Another maker\'s app with many more privacy switches. Opens its page in your browser.', 'Open', '#shutup10');
write('tweaks.json', tweaks);
console.log(apps.length, 'apps', tweaks.length, 'tweaks');
