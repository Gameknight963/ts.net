export { PublicOptions as exportedOptions };

namespace PublicOptions {
    export const DEFAULT = { score: 40 };
}

namespace UpdatedOptions {
    export const DEFAULT = { score: 50 };
}

// @ts-expect-error Namespace exports are writable at runtime.
[UpdatedOptions.DEFAULT] = [{ score: 51 }];
export function updatedScore(): number {
    return UpdatedOptions.DEFAULT.score;
}

function readEarly(options: { score: number } = EarlyOptions.DEFAULT): number {
    return options.score;
}

let earlyCall = false;
try { readEarly(); } catch (error) { earlyCall = error instanceof TypeError; }
export { earlyCall };

namespace EarlyOptions {
    export const DEFAULT = { score: 60 };
}

let inheritedSetter = 0;
const objectAlias = Object;
objectAlias.defineProperty(objectAlias.prototype, "SCORE", {
    configurable: true,
    set(value: number): void { inheritedSetter = value; },
});

namespace WithInheritedSetter {
    export const SCORE = 70;
}

delete (objectAlias.prototype as { SCORE?: number }).SCORE;
export { inheritedSetter };
console.log(typeof WithInheritedSetter.SCORE);
