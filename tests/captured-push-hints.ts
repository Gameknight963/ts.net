export {};

function conditional(): string {
    const values: (() => number)[] = [];
    for (let i = 0; i < 4; i++) {
        if (i > 1) values.push(() => i);
        else if (i === 1) values.push(() => -i);
    }
    return values.map(read => read()).join(',');
}
console.log('conditional', conditional());

function alternate(): string {
    const values: (() => number)[] = [];
    for (let i = 0; i < 3; i++) {
        if (i !== 0) values.push(() => i);
        values.push(() => i + 10);
    }
    return values.map(read => read()).join(',');
}
console.log('alternate', alternate());

function nested(): string {
    const values: (() => number)[] = [];
    for (let i = 0; i < 3; i++)
        for (let j = 0; j < 2; j++) values.push(() => i * 10 + j);
    return values.map(read => read()).join(',');
}
console.log('nested', nested());

function effects(): string {
    const values: (() => number)[] = [];
    for (let i = 0; i < 3; i++) values.push((values.push(() => 100), () => i));
    return values.map(read => read()).join(',');
}
console.log('argument length', effects());

function frozen(): string {
    const values: (() => number)[] = [];
    try { for (let i = 0; i < 2; i++) values.push((Object.freeze(values), () => i)); }
    catch (error) { return (error as Error).name; }
    return 'missing error';
}
console.log('frozen argument', frozen());

function proxied(): string {
    let gets = 0;
    const target: (() => number)[] = [];
    const values = new Proxy(target, {get(target, key, receiver) {
        if (key === 'push') gets++;
        return Reflect.get(target, key, receiver);
    }});
    for (let i = 0; i < 3; i++) values.push(() => i);
    return gets + ':' + target.map(read => read()).join(',');
}
console.log('proxy', proxied());

function fresh(): string {
    const all: (() => number)[][] = [];
    for (let i = 0; i < 3; i++) {
        const values: (() => number)[] = [];
        values.push(() => i);
        all.push(values);
    }
    return all.map(values => values[0]()).join(',');
}
console.log('fresh arrays', fresh());
