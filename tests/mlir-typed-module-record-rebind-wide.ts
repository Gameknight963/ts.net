export {};

interface Settings { enabled: boolean; label: string }

let settings: Settings = { enabled: false, label: "initial" };

function replaceSettings(value: Settings): void {
    settings = value;
}

function readSettings(): string {
    return `${settings.enabled}:${settings.label}`;
}

const wider = { enabled: true, label: "replacement", extra: 42 };
replaceSettings(wider);
console.log(readSettings(), wider.extra);
