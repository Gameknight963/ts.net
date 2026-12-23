export {};

interface Settings { enabled: boolean; label: string }

let settings: Settings = { enabled: false, label: "initial" };

function replaceSettings(value: Settings): void {
    settings = value;
}

function readSettings(): string {
    return `${settings.enabled}:${settings.label}`;
}

const oldSettings = settings;
replaceSettings({ enabled: true, label: "replacement" });
oldSettings.label = oldSettings.label + "-kept";
console.log(readSettings(), `${oldSettings.enabled}:${oldSettings.label}`);

const currentSettings = settings;
currentSettings.enabled = false;
console.log(readSettings());

settings = { enabled: true, label: "direct" };
console.log(readSettings());
