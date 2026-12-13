export {};

function read(text: string, keep: boolean, fallback: boolean): string | false {
    if (keep) return text;
    return fallback as false;
}

function inspect(keep: boolean, fallback: boolean): void {
    const value = read("text", keep, fallback);
    console.log(value !== false ? value.length : 0);
}

inspect(true, true);
inspect(false, false);
inspect(false, true);
