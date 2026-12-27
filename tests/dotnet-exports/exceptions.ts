import { Failure, DerivedFailure, Provider } from "dotnet:Example";

/** @dotnet Errors.Custom */
export class Custom extends Failure {
    constructor(message: string) { super(message); }
}

/** @dotnet Errors.Api */
export function fail(error: Failure): void {
    try { throw error; }
    finally { error.Record(); }
}

/** @dotnet Errors.Api */
export function local(): void {
    throw new Custom("local");
}

/** @dotnet Errors.Api */
export function caught(): boolean {
    try { Provider.Raise(new DerivedFailure("caught")); }
    catch { return true; }
    return false;
}

/** @dotnet Errors.Api */
export function guarded(error: Failure): boolean {
    try { Provider.Raise(error); }
    catch (ex: unknown) {
        if (!(ex instanceof DerivedFailure)) throw ex;
        ex.Record();
        return true;
    } finally { error.Record(); }
    return false;
}

/** @dotnet Errors.Api */
export function outer(error: Failure): boolean {
    try { return guarded(error); }
    catch (ex: unknown) {
        if (ex instanceof Failure) { ex.Record(); return false; }
        else throw ex;
    }
}

/** @dotnet Errors.Api */
export function filtered(error: Failure): void {
    try { Provider.Raise(error); }
    catch (ex: unknown) {
        if (!(ex instanceof Failure)) throw ex;
        if (ex.Calls === 0) throw ex;
        ex.Record();
    }
}

/** @dotnet Errors.Api */
export function deniedByCount(error: Failure): boolean {
    try { Provider.Raise(error); }
    catch (ex: unknown) {
        if (!(ex instanceof DerivedFailure) || ex.Calls === 0) throw ex;
        ex.Record();
        return true;
    }
    return false;
}

/** @dotnet Errors.Api */
export function allowedByCount(error: Failure): boolean {
    try { Provider.Raise(error); }
    catch (ex: unknown) {
        if (ex instanceof DerivedFailure && ex.Calls > 0) {
            ex.Record();
            return true;
        } else throw ex;
    }
    return false;
}

/** @dotnet Errors.Api */
export function acceptOrThrow(error: Failure): boolean {
    try { Provider.Raise(error); }
    catch (ex: unknown) {
        if (ex instanceof DerivedFailure && ex.Calls > 0) {
            ex.Record();
            return true;
        }
        throw ex;
    }
    return false;
}

/** @dotnet Errors.Api */
export function predicate(error: Failure): void {
    try { Provider.Raise(error); }
    catch (ex: unknown) {
        if (ex instanceof DerivedFailure && Provider.Accept(ex)) ex.Record();
        throw ex;
    }
}

/** @dotnet Errors.Api */
export function again(error: Failure, propagate: boolean): boolean {
    try { Provider.Raise(error); }
    catch (e: unknown) {
        if (propagate) throw e;
        return true;
    } finally { error.Record(); }
    return false;
}

/** @dotnet Errors.Api */
export function shadow(first: Failure, second: Failure, propagate: boolean): void {
    try { Provider.Raise(first); }
    catch (e: unknown) {
        try { Provider.Raise(second); }
        catch (e: unknown) {
            if (propagate) throw e;
        }
        throw e;
    }
}

/** @dotnet Errors.Api */
export function nested(first: Failure, second: Failure): void {
    try { Provider.Raise(first); }
    catch (ex: unknown) {
        if (!(ex instanceof Failure)) throw ex;
        try { Provider.Raise(second); }
        catch (inner: unknown) {
            if (!(inner instanceof Failure)) throw inner;
            if (inner.Calls === 0) throw ex;
            throw inner;
        }
    }
}
