module Build.NormalReference

open Build.DecimalReference
open Build.DistributionTables

// The positive lower incomplete gamma series at shape 1/2. Dividing by exp(z²/2)
// keeps the intermediate exponential from rounding to zero in the far tails.
let survival (c: Precision) =
    let rootTwoPi = c.Sqrt(2I * c.Pi)

    fun z ->
        let square = c.Mul(z, z)
        let mutable term, total, n = abs z, abs z, 0I

        while term <> 0I do
            n <- n + 1I
            term <- c.Mul(term, square) / (2I * n + 1I)
            total <- total + term

        let integral = c.Div(c.Div(total, c.Exp(square / 2I)), rootTwoPi)
        c.One / 2I + (if z < 0I then integral else -integral)

let quantile (c: Precision) p =
    let sf = survival c

    if p <= c.One / 2I then
        invert (fun x -> sf (-x)) p (-40I * c.One) 0I
    else
        invert (fun x -> -sf x) (p - c.One) 0I (40I * c.One)

let private check () =
    let c = Precision 90
    let one = c.One
    let tolerance = one / pown 10I 50

    let gammaP1 x =
        let mutable n, term, total = 1I, one, one

        while term <> 0I do
            n <- n + 1I
            term <- c.Mul(term, x) / n
            total <- total + term

        c.Div(c.Mul(x, total), c.Exp x)

    let check value =
        if abs value > tolerance then
            failwith "Normal reference identity failed."

    check (survival c 0I - one / 2I)

    for x in [ c.FromDouble 0.3; 7I * one ] do
        check (gammaP1 x - (one - c.Exp(-x)))

    check (c.Exp(GammaReference.lnGamma c (10I * one)) - 362880I * one)
    check (GammaReference.lnGamma c (one / 2I) - c.Ln(c.Sqrt c.Pi))

let generate () =
    check ()

    let points =
        [
            -37.
            -30.
            -10.
            -5.
            -1.96
            -1.
            -0.5
            0.
            0.3
            1.
            1.96
            3.
            5.
            8.
            10.
            30.
            37.
        ]

    let rows =
        [
            for x in points ->
                let tail z =
                    evaluate 330 (fun c -> survival c (c.FromDouble z))

                [ x; tail (-x); tail x ]
        ]

    let shifted =
        [
            for x in [ -5.; 1.; 3.; 7.5 ] -> [ x; evaluate 30 (fun c -> survival c (c.FromDouble((3. - x) / 2.))) ]
        ]

    let quantiles =
        [
            for p in [ 1e-300; 1e-100; 1e-10; 0.025; 0.3; 0.975; 1. - 1e-10 ] ->
                let extra = 32 + int (ceil (-log10(min p (1. - p))))
                [ p; evaluate extra (fun c -> quantile c (c.FromDouble p)) ]
        ]

    section
        "normal"
        [
            emit "normalCases" rows
            emit "normalShiftedCases" shifted
            emit "normalQuantileCases" quantiles
        ]

let lognormal () =
    check ()

    let rows =
        [
            for x in [ 1e-10; 0.1; 1.; 2.; 10.; 1000. ] ->
                let tail sign =
                    evaluate 250 (fun c ->
                        let z = c.Div(c.Ln(c.FromDouble x) - c.One / 2I, c.FromDouble 0.8)
                        survival c (sign * z))

                [ x; tail -1I; tail 1I ]
        ]

    section "lognormal" [ emit "logNormalCases" rows ]
