export {};

function argument(timestamp: number): number {
    console.log("time", timestamp);
    return timestamp;
}

function show(timestamp: number): number {
    const date = new Date(argument(timestamp)), year = date.getFullYear();
    console.log(year, date.getMonth(), date.getDate(), date.getDay(), date.getHours(),
        date.getMinutes(), date.getSeconds(), date.getMilliseconds());
    return date.getTime();
}

function parse(): number {
    const date = new Date("2026-07-12T03:04:05.006Z");
    console.log(date.getFullYear(), date.getMonth(), date.getDate(), date.getHours());
    return date.getTime();
}

console.log(show(1772956800999), show(8640000000000000), show(0 / 0), parse());
