export {};

function inspect(flag: boolean = true): void {
    console.log(typeof flag, flag && 8, flag || "fallback");
}

inspect(true);
inspect(false);
const runtimeCall: any = inspect;
runtimeCall("");
runtimeCall(0);
runtimeCall(null);
runtimeCall("yes");
runtimeCall(undefined);
runtimeCall();

const arrow = (flag: boolean): void => console.log(typeof flag, flag && 8);
const runtimeArrow: any = arrow;
runtimeArrow("");
runtimeArrow(false);
runtimeArrow(true);

const incoming: any = { flag: "" };
const record: { flag: boolean } = incoming;
runtimeArrow(record.flag);
runtimeArrow(record["flag"]);

const typed: { flag: boolean } = { flag: true };
console.log(8 + (typed.flag as unknown as number), (typed.flag as unknown as number) * 4);
