interface Options {
    count: number;
}

function schedule(options: Options): void {
    setTimeout(() => { console.log("after reassigning", options.count); }, 0);
    options = { count: 10 };
}

schedule({ count: 1 });
