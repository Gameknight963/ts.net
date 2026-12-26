type Options = { onToken: (text: string) => boolean };

function hasText(text: string): boolean {
    return text.length > 0;
}

function hasNoText(text: string): boolean {
    return text.length === 0;
}

const options: Options = { onToken: hasText };

function check(text: string): boolean {
    return options.onToken(text);
}

console.log(check("value"), check(""));
options.onToken = hasNoText;
console.log(check("value"), check(""));

// These methods need delegates at construction even without any calls.
export const hooks = {
    start<T extends string>(): void {},
    stop<T extends string>(): void {}
};

interface Listener {
    update({ active }?: { active: boolean }): void;
}

export const listener: Listener = {
    update: (_options: { active: boolean } | undefined): void => {}
};
