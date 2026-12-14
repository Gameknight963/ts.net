export {};

function token(text: string): { title: string | null } {
    const title = text || null;
    return { title };
}

function inspect(text: string): void {
    const result = token(text);
    console.log(result.title === null, result.title === undefined, typeof result.title);
}

inspect("");
inspect("reference");
const titles: string[] = [];
inspect(titles[0]);
