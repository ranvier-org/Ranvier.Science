module Build.DistributionTables

open System
open Build.DecimalReference

let evaluate extra f =
    verify (fun digits ->
        let c = Precision(digits + extra)
        c.ToDouble(f c))

let emit name (rows: float list list) =
    let fields = String.concat " * " (List.replicate rows.Head.Length "float")

    [
        yield "let private " + name + ": struct (" + fields + ")[] ="
        yield "    [|"
        for row in rows do
            yield "        struct (" + String.concat ", " (List.map literal row) + ")"
        yield "    |]"
        yield ""
    ]

let section name tables =
    String.concat "\n" ([ "// ./build.sh reference " + name; "" ] @ List.concat tables)

let invert f target lo hi =
    if f lo > target || f hi < target then
        invalidArg "target" "Bisection endpoints do not bracket the target."

    let mutable lower, upper = lo, hi

    for _ in 1..200 do
        let mid = (lower + upper) / 2I
        if f mid < target then lower <- mid else upper <- mid

    (lower + upper) / 2I
