module Build.ErfReference

open System
open Build.DecimalReference

let series (ctx: Precision) x =
    let square = ctx.Mul(x, x)
    let mutable total, power, n = x, x, 0I
    let mutable finished = false

    while not finished do
        n <- n + 1I
        power <- -ctx.Mul(power, square) / n
        let term = power / (2I * n + 1I)

        if term = 0I then
            finished <- true
        else
            total <- total + term

    ctx.Div(2I * total, ctx.Sqrt(ctx.Pi))

let private evaluate complement (x: float) =
    verify (fun digits ->
        let tiny = if x = 0. then 0. else max 0. (-Math.Log10(abs x))
        let cancellation = (if complement then 2. else 1.) * x * x / log 10.
        let ctx = Precision(digits + 12 + int (ceil (tiny + cancellation)))
        let value = series ctx (ctx.FromDouble x)
        ctx.ToDouble(if complement then ctx.One - value else value))

let private cases name xs complement =
    [
        yield "let private " + name + ": (float * float)[] ="
        yield "    [|"
        for x in xs do
            yield "        " + literal x + ", " + literal (evaluate complement x)
        yield "    |]"
        yield ""
    ]

let generate () =
    let erfInputs =
        [
            1e-300
            1e-20
            1e-8
            0.1
            0.4
            0.5
            0.9
            1.
            1.5
            1.99
            2.
            2.5
            3.
            4.
            5.
            6.
            -0.7
            -3.
            1.4155672647003859
            1.3842121810791699
            -0.5754788416632675
        ]

    let erfcInputs =
        [
            -6.
            -3.
            -1.
            -0.5
            1e-10
            0.3
            0.5
            0.9
            1.
            1.5
            1.99
            2.
            2.01
            2.5
            3.
            4.5
            6.
            10.
            15.
            20.
            26.
            26.2
            1.9900586191485314
            1.9965492769326505
            1.993136684222406
            1.9984920195828624
            1.9999999999999993
            1.7971114942683344
            1.799206427704676
            2.097369509069908
            13.556885625435964
            26.079080580576477
            26.209397193028817
            1.9984023829417783
            1.9952152428717123
        ]

    let constant n =
        verify (fun digits ->
            let ctx = Precision digits
            ctx.ToDouble(ctx.Div(n * ctx.One, ctx.Sqrt(ctx.Pi))))
        |> literal

    String.concat
        "\n"
        ([
            "// ./build.sh reference erf"
            ""
            "// 2 / sqrt(pi) and 1 / sqrt(pi):"
            "//   two_over_sqrt_pi = " + constant 2I
            "//   one_over_sqrt_pi = " + constant 1I
            ""
         ]
         @ cases "erfCases" erfInputs false
         @ cases "erfcCases" erfcInputs true)
