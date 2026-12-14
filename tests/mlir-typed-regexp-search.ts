export {};

const rules = { nonSpace: /\S/ };
function firstContent(text: string): number {
    return text.search(rules.nonSpace);
}

const global = /a/g;
const sticky = /a/y;
global.lastIndex = -0;
sticky.lastIndex = 2;
console.log(firstContent("   content"), firstContent("   "), "".search(/$/));
console.log("ba".search(global), 1 / global.lastIndex, "ba".search(sticky), sticky.lastIndex);
console.log("ab".search(sticky), sticky.lastIndex, "💡K".search(/K/iu));
