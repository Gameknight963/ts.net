export {};

type Entry = { text: string };

class Builder {
    add(items: Entry[] = []): number {
        items.push({ text: "new" });
        return items.length;
    }
}

const builder = new Builder();
console.log(builder.add());
try {
    builder.add(null as unknown as Entry[]);
} catch (error) {
    console.log(error instanceof TypeError);
}
