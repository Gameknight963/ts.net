export {};

type Options = { compare?: (actual: string, expected: string) => boolean };

function countMatches(text: string, options: Options = {}): number {
    const lines = text.split(",");
    const compare = options.compare || ((actual: string, expected: string): boolean => actual === expected);
    function visit(index: number): number {
        if (index >= lines.length) return 0;
        return (compare(lines[index], "target") ? 1 : 0) + visit(index + 1);
    }
    return visit(0);
}

function forward(text: string, options: Options = {}): number {
    return countMatches(text, options);
}

console.log(forward("target,other,target"));
console.log(forward("target,other,target", {
    compare: (actual: string, expected: string): boolean => actual !== expected
}));

class ObserveCapturedOptions {
    run(options: { limit?: number }): number {
        const observe = (): number => Object.keys(options).length + (options.limit ?? 1);
        return observe();
    }
}
console.log(new ObserveCapturedOptions().run({}), new ObserveCapturedOptions().run({ limit: 4 }));

class OptionalSettingsReceiver {
    withDefault(options: { limit?: number } = {}): number {
        return options.limit ?? 7;
    }
    required(options: { limit?: number }): number {
        return options.limit ?? 7;
    }
}
const optionalSettingsReceiver = new OptionalSettingsReceiver();
function forwardMixedSettings(options?: { limit?: number }): number {
    return optionalSettingsReceiver.withDefault(options);
}
function forwardReassignedSettings(options?: { limit?: number }): number {
    options = { limit: 11 };
    return optionalSettingsReceiver.withDefault(options);
}
function forwardRequiredSettings(options?: { limit?: number }): number {
    return optionalSettingsReceiver.required(options!);
}
console.log(forwardMixedSettings(), forwardMixedSettings({ limit: 9 }), forwardReassignedSettings());
try { forwardRequiredSettings(); } catch { console.log("missing required settings"); }
console.log(forwardRequiredSettings({}));

type MembershipCallback = (value: number) => void;
type MembershipOptions = { callback?: MembershipCallback };

function inspectOptions(options: MembershipOptions | MembershipCallback = {}): number {
    if (typeof options === "function") return 1;
    if ("callback" in options) return 2;
    if ("constructor" in options) return 3;
    return 4;
}

const membershipCallback: MembershipCallback = (_value: number): void => {};
console.log(inspectOptions(), inspectOptions(membershipCallback), inspectOptions({ callback: membershipCallback }));

function inspectEmptyOptions(options: MembershipOptions = {}): boolean {
    if ("callback" in options) return true;
    return false;
}
const optionsPrototype = Object.getPrototypeOf({}) as MembershipOptions;
optionsPrototype.callback = membershipCallback;
try { console.log(inspectEmptyOptions()); }
finally { delete optionsPrototype.callback; }

function readScheduledOptions(options: { step?: number }, later: boolean): number {
    const read = (): number => options.step ?? 3;
    if (later) {
        setTimeout(() => { console.log(options.step); }, 0);
    }
    return read();
}
console.log(readScheduledOptions({ step: 8 }, true));

class ScheduledSettingsReader {
    run(seed: number, options: MembershipOptions = {}): number {
        let callback: MembershipCallback | undefined;
        if ("callback" in options) callback = options.callback;
        return this.finish(seed, callback);
    }

    runWithEffect(seed: number): number {
        const callback = (void console.log("initialized")) as undefined;
        return this.finish(seed, callback);
    }

    private finish(seed: number, callback: MembershipCallback | undefined): number {
        if (callback) setTimeout(() => { callback(seed); }, 0);
        return seed + 1;
    }
}

const scheduledSettingsReader = new ScheduledSettingsReader();
console.log(scheduledSettingsReader.run(3));
console.log(scheduledSettingsReader.runWithEffect(5));
console.log(scheduledSettingsReader.run(7, { callback: (value: number): void => console.log(value) }));

function observeOptionalSettings(options?: { limit?: number }): number {
    const offset = options ? 20 : 0;
    return offset + optionalSettingsReceiver.withDefault(options);
}
console.log(observeOptionalSettings(), observeOptionalSettings({}), observeOptionalSettings({ limit: 9 }));

function observeCallbackKey(options: MembershipOptions & { limit?: number } = {}): number {
    if ("callback" in options) return options.limit ?? 6;
    return 0;
}
console.log(observeCallbackKey({ limit: 9 }), observeCallbackKey({ limit: 9, callback: undefined }));
try { observeOptionalSettings(null as unknown as undefined); } catch { console.log("null does not use the default"); }
