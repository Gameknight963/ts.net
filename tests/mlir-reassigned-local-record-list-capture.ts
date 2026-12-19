interface Entry { value: number }

function collect(): number {
    let entries: Entry[] = [{ value: 1 }];
    function first(): number { return entries[0].value; }
    entries = [{ value: 7 }];
    return first();
}

console.log(collect());
