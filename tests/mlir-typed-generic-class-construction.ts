export {};

type Token = { text: string; weight: number };

class TextRenderer<Tag> {
    private weight: number = 0;
    render({ text, weight }: Token): string {
        this.weight += weight;
        return text;
    }
    count(): number { return this.weight; }
}

const first = new TextRenderer<string>();
const second = new TextRenderer<number>();
console.log(first.render({ text: "first", weight: 3 }));
console.log(second.render({ text: "second", weight: 5 }));
console.log(first.render({ text: "again", weight: 2 }), first.count(), second.count());
