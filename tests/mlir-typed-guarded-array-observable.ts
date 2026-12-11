export {};

let fallbacks = 0;

function fallback(): number {
    return ++fallbacks;
}

function inspectLabel(text?: string): void {
    const bytes = text && new TextEncoder().encode(text);
    const kept = bytes ?? fallback();
    console.log(typeof bytes, typeof kept, bytes === "");
}

inspectLabel();
inspectLabel("");
inspectLabel("π");
console.log(fallbacks);
