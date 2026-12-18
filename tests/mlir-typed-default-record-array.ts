interface Entry { value: number }

function create(entries: Entry[] = []): Entry[] {
    entries.push({ value: entries.length + 1 });
    return entries;
}

const first = create();
const second = create();
const third = create(undefined);
const fourth = create([]);
console.log(first !== second, second !== third, third !== fourth,
    first[0].value, second[0].value, third[0].value, fourth[0].value);
