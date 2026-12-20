class CustomGuardBox {
    value!: number;

    static [Symbol.hasInstance](value: object): boolean {
        return 'value' in value && (value as { value: number }).value === 4;
    }

    constructor(value: number) {
        if (!(this instanceof CustomGuardBox)) return new CustomGuardBox(value);
        this.value = value;
    }
}

console.log('declaration only');
