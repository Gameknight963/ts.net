let reads: number = 0;
const source = {
    tabSize: 2,
    get keepLines(): boolean {
        reads++;
        return true;
    }
};
const getterResult = { ...source, keepLines: false };
console.log(getterResult.tabSize, getterResult.keepLines, reads);
