export {};

function part(value: number): number {
    console.log(value);
    return value;
}

function run(): void {
    const twoParts = new Date(2024, 0);
    console.log(twoParts.getTime(), twoParts.getFullYear(), twoParts.getMonth(), twoParts.getDate());
    console.log(+(new Date(2024, 0, 1) as unknown as number));
    const invalidComponent = new Date(2024, 0, 0 / 0);
    console.log(invalidComponent.getTime());

    const ordered = new Date(part(2024), part(1), part(2), part(3), part(4), part(5), part(6));
    console.log(ordered.getTime(), ordered.getFullYear(), ordered.getMonth(), ordered.getDate(),
    ordered.getHours(), ordered.getMinutes(), ordered.getSeconds(), ordered.getMilliseconds());

    const earlyYears = new Date(99.9, -1.2, 0.9, 0.5, -1.5, 60.9, 1.8);
    console.log(earlyYears.getTime(), earlyYears.getFullYear(), earlyYears.getMonth(), earlyYears.getDate(),
    earlyYears.getHours(), earlyYears.getMinutes(), earlyYears.getSeconds(), earlyYears.getMilliseconds());

    const year2000 = new Date(2000, 0, 1);
    console.log(year2000.getTime(), year2000.getFullYear());

    const daylightGap = new Date(2024, 2, 10, 2, 30);
    const daylightRepeat = new Date(2024, 10, 3, 1, 30);
    console.log(daylightGap.getTime(), daylightGap.getHours(), daylightGap.getMinutes(),
        daylightRepeat.getTime(), daylightRepeat.getHours(), daylightRepeat.getMinutes());

    const invalid = new Date(300000, 0, 1);
    console.log(invalid.getTime(), invalid.getFullYear());
}

run();
