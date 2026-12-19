interface Entry { value: number }

let later: (() => void) | undefined;

function register(errors: Entry[]): void {
    later = (): void => { errors.push({ value: 5 }); };
}

const errors: Entry[] = [];
register(errors);
if (later !== undefined) later();
console.log(errors.length, errors[0]?.value);
