export {};

type Header = { size: number; flag?: number };

function makeHeader(size: number, flag?: number): Header {
    if (size === 10) return { size };
    if (flag === undefined) return { size, flag: undefined };
    return { size, flag };
}

function printHeader(header: Header): void {
    console.log(header.size, header.flag === 1, header.flag ?? -1);
}

function print(index: number): void {
    const headers: Header[] = [];
    headers.push(makeHeader(10), makeHeader(20, 0), makeHeader(30, 1), makeHeader(40));
    const header = headers[index];
    printHeader(header);
}

print(0);
print(1);
print(2);
print(3);
