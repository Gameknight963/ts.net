export {};
function transition(key: string): string {
    switch (key) {
        case 'zero': return 'one';
        case 'one': return 'two';
        case 'two': return 'three';
        case 'three': return 'four';
        case 'four': return 'five';
        case 'five': return 'six';
        case 'six': return 'seven';
        case 'seven': return 'eight';
        case 'eight': return 'nine';
        case 'nine': return 'ten';
        case 'ten': return 'eleven';
        case 'eleven': return 'twelve';
        case 'twelve': return 'thirteen';
        case 'thirteen': return 'fourteen';
        case 'fourteen': return 'fifteen';
        case 'fifteen': return 'zero';
        default: return 'zero';
    }
}
function work(): number {
    let key = 'zero';
    let total = 0;
    for (let i = 0; i < 200000; i++) {
        key = transition(key);
        total += key.length;
    }
    return total;
}
console.log(work());
