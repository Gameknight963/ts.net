import { ConfigureAwait } from "dotnet:System.Threading.Tasks.TaskAsyncEnumerableExtensions";
import { Task, Task_1 as ResultTask, ValueTask, ValueTask_1 as ResultValueTask } from "dotnet:System.Threading.Tasks";
import { CancellationToken } from "dotnet:System.Threading";
import { Action, Func, Exception, IAsyncDisposable } from "dotnet:System";
import type { int } from "dotnet";

/** @dotnet Jobs.Api */
export function delay(ms: int, token: CancellationToken): Task {
    return Task.Delay(ms, token);
}

/** @dotnet Jobs.Api */
export function dispose(value: IAsyncDisposable): ValueTask {
    return value.DisposeAsync();
}

/** @dotnet Jobs.Api */
export function task(value: int): ResultTask<int> {
    return Task.FromResult<int>(value);
}

/** @dotnet Jobs.Api */
export function convert(value: ResultValueTask<int>): ResultTask<int> {
    return value.AsTask();
}

/** @dotnet Jobs.Api */
export function read(value: ResultTask<int>): int {
    return value.GetAwaiter().GetResult();
}

/** @dotnet Jobs.Api */
export function onReady(value: ResultTask<int>, continuation: Action): void {
    value.GetAwaiter().OnCompleted(continuation);
}

/** @dotnet Jobs.Api */
export async function addAsync(task: ResultTask<int>, count: int): Promise<int> {
    if (count < 0) return -1;
    const increment: int = count + 2;
    const value: int = await task;
    return value + increment;
}

/** @dotnet Jobs.Api */
export async function afterAsync(task: Task, count: int): Promise<int> {
    await task;
    return count;
}

/** @dotnet Jobs.Api */
export async function consumeAsync(task: ResultTask<int>): Promise<void> {
    await task;
}

/** @dotnet Jobs.Api */
export async function readAsync(task: ResultValueTask<int>): Promise<int> {
    return await task;
}

/** @dotnet Jobs.Api */
export async function disposeAsync(value: IAsyncDisposable): Promise<void> {
    await value.DisposeAsync();
}

/** @dotnet Jobs.Api */
export async function throwAsync(error: Exception): Promise<int> {
    throw error;
}

/** @dotnet Jobs.Api */
export async function chainAsync(task: ResultTask<int>): Promise<int> {
    const value: int = await addAsync(task, 2);
    return value + 1;
}

/** @dotnet Jobs.Api */
export async function sumAsync(first: ResultTask<int>, second: ResultTask<int>, third: ResultTask<int>, offset: int): Promise<int> {
    const x: int = await first;
    const y: int = await second;
    const z: int = await third;
    return x + y + z + offset;
}

/** @dotnet Jobs.Api */
export function makeCounters(start: int): Func<Func<int>> {
    let total: int = start;
    return new Func<Func<int>>((): Func<int> => {
        let local: int = 0;
        return new Func<int>((): int => ++total + ++local);
    });
}

/** @dotnet Jobs.Api */
export async function useAsync(resource: IAsyncDisposable, input: ResultTask<int>): Promise<int> {
    await using lease: IAsyncDisposable = resource;
    return await input;
}

/** @dotnet Jobs.Api */
export async function failUsing(resource: IAsyncDisposable, error: Exception): Promise<void> {
    await using lease: IAsyncDisposable = resource;
    throw error;
}

/** @dotnet Jobs.Api */
export async function usePair(first: IAsyncDisposable, second: IAsyncDisposable): Promise<void> {
    await using a: IAsyncDisposable = first;
    await using b: IAsyncDisposable = second;
}

/** @dotnet Jobs.Api */
export async function acquirePair(first: IAsyncDisposable, open: Func<IAsyncDisposable>): Promise<void> {
    await using a: IAsyncDisposable = first, b: IAsyncDisposable = open.Invoke();
}

/** @dotnet Jobs.AsyncOwner */
export class AsyncOwner implements IAsyncDisposable {
    readonly [Symbol.asyncDispose] = this.DisposeAsync;
    Closed: boolean = false;
    DisposeAsync(): ValueTask {
        this.Closed = true;
        return ValueTask.CompletedTask;
    }
}

const owner: AsyncOwner = new AsyncOwner();
const pending: ValueTask = dispose(owner);
const another: AsyncOwner = new AsyncOwner();
another.ConfigureAwait(false).DisposeAsync().GetAwaiter().GetResult();
console.log(read(task(42)), pending.IsCompletedSuccessfully, owner.Closed, another.Closed);
