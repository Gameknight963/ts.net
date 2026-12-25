export {};

interface Settings { enabled: boolean; label: string }

let settings: Settings = { enabled: false, label: "initial" };

function replaceSettings(value: Settings): void {
    settings = value;
}

function readSettings(): string {
    return `${settings.enabled}:${settings.label}`;
}

class SettingsOwner {
    readonly options: Settings;

    constructor(options?: Settings) {
        this.options = options || settings;
    }

    read(): string {
        return `${this.options.enabled}:${this.options.label}`;
    }
}

const ownerBeforeReplacement = new SettingsOwner();

const oldSettings = settings;
replaceSettings({ enabled: true, label: "replacement" });
oldSettings.label = oldSettings.label + "-kept";
console.log(readSettings(), `${oldSettings.enabled}:${oldSettings.label}`, ownerBeforeReplacement.read());
console.log(new SettingsOwner().read());

const currentSettings = settings;
currentSettings.enabled = false;
console.log(readSettings());

settings = { enabled: true, label: "direct" };
console.log(readSettings());
