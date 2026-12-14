type CreateRegex = (index: number) => RegExp;

function cachedRegex(create: CreateRegex): CreateRegex {
    const entries: RegExp[] = [];
    return (index: number): RegExp => {
        let entry = entries[index];
        if (!entry) {
            entry = create(index);
            entries[index] = entry;
        }
        return entry;
    };
}

export const other = {
    anyLine: /\n.*\n/,
    cached: cachedRegex((index: number): RegExp => new RegExp(`^a{${index + 1}}`, "g")),
    unusedTest: { exec: () => null },
};
