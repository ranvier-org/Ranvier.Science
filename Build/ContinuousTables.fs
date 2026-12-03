module Build.ContinuousTables

open Build.ContinuousReference
open Build.DecimalReference
open Build.DistributionTables

type private Family =
    | Gamma
    | ChiSquared
    | Beta
    | Student
    | Fisher

let private create family (c: Precision) args =
    match family, List.map c.FromDouble args with
    | Gamma, [ k; s ] -> gamma c k s
    | ChiSquared, [ n ] -> gamma c (n / 2I) (2I * c.One)
    | Beta, [ a; b ] -> beta c a b
    | Student, [ n ] -> student c n
    | Fisher, [ m; n ] -> fisher c m n
    | _ -> invalidArg "args" "Unexpected number of distribution parameters."

let private observations extra family points =
    [
        for args, xs in points do
            for x in xs ->
                let result get =
                    evaluate extra (fun c -> get (create family c args) (c.FromDouble x))

                args
                @ [
                    x
                    result (fun d -> d.Cdf)
                    result (fun d -> d.Survival)
                    result (fun d -> d.Density)
                ]
    ]

let private standard command label family points =
    checkHelpers ()

    let quantiles =
        [
            for args, _ in points do
                for p in [ 0.05; 0.975 ] ->
                    args
                    @ [ p; evaluate 22 (fun c -> (create family c args).Quantile(c.FromDouble p)) ]
        ]

    section
        command
        [
            emit (label + "Cases") (observations 45 family points)
            emit (label + "QuantileCases") quantiles
        ]

let generateGamma () =
    standard
        "dist-gamma"
        "gamma"
        Gamma
        [
            [ 2.5; 2. ], [ 1e-5; 0.1; 1.; 5.; 20.; 100. ]
            [ 0.5; 1. ], [ 1e-10; 0.01; 0.5; 3.; 50. ]
            [ 100.; 1. ], [ 60.; 90.; 100.; 110.; 150. ]
        ]

let generateChiSquared () =
    standard
        "dist-chi-squared"
        "chiSquared"
        ChiSquared
        [ [ 3. ], [ 0.01; 1.; 3.; 10.; 50. ]; [ 10. ], [ 1.; 10.; 30.; 100. ] ]

let generateBeta () =
    standard "dist-beta" "beta" Beta [ [ 2.5; 3.5 ], [ 1e-6; 0.1; 0.4; 0.8; 0.999 ] ]

let generateStudent () =
    let xs = [ -1000.; -10.; -2.5; -1.; 0.4; 1.96; 4.; 100. ]
    standard "dist-student-t" "studentT" Student [ for n in [ 2.5; 5.; 30. ] -> [ n ], xs ]

let generateFisher () =
    standard
        "dist-fisher-f"
        "fisherF"
        Fisher
        [
            [ 5.; 10. ], [ 0.01; 0.5; 1.; 3.; 20.; 1000. ]
            [ 2.; 30. ], [ 0.1; 1.; 5.; 50. ]
        ]

let generateRegimes () =
    checkHelpers ()

    section
        "dist-regimes"
        [
            emit "studentTRegimeCases" (observations 48 Student [ [ 100. ], [ -9.; -5.; -1.01; -0.99; 0.99; 1.01 ] ])
            emit "betaRegimeCases" (observations 48 Beta [ [ 0.5; 100. ], [ 1e-20; 1e-10; 1e-6 ] ])
            emit
                "fisherFRegimeCases"
                (observations 48 Fisher [ [ 100.; 0.5 ], [ 1e3; 1e20 ]; [ 0.5; 100. ], [ 1e-20; 1e-3 ] ])
        ]


// Factor exp(-t) out of the finite sum. Its first normalized term can be smaller
// than the fixed-point unit even when the final probability is well resolved.
let private poissonHead (c: Precision) n t =
    let gcd = System.Numerics.BigInteger.GreatestCommonDivisor(t, c.One)
    let numerator, denominator = t / gcd, c.One / gcd
    let mutable term, sum = c.One, c.One

    for k in 1 .. n - 1 do
        term <- term * numerator / (bigint k * denominator)
        sum <- sum + term

    c.Div(sum, c.Exp t)

let private poissonTail (c: Precision) (n: int) t =
    let mutable k = bigint n

    let mutable term =
        c.Exp(k * c.Ln(t) - t - GammaReference.lnGamma c ((k + 1I) * c.One))

    let mutable sum = term

    while term <> 0I || k * c.One <= t do
        k <- k + 1I
        term <- term * t / (k * c.One)
        sum <- sum + term

    sum

let generateEdges () =
    checkHelpers ()
    let ctx = Precision 80

    for n, x in [ 3, 2.5; 40, 37. ] do
        let t, a = ctx.FromDouble x, bigint n * ctx.One

        if
            abs (poissonHead ctx n t - IncompleteReference.gammaQ ctx a t) > ctx.One / pown 10I 50
            || abs (poissonTail ctx n t - IncompleteReference.gammaP ctx a t) > ctx.One / pown 10I 50
        then
            failwith "Poisson head or tail disagrees with the incomplete gamma identity."

    let largeChi =
        [
            for x in [ 98000.; 99500.; 100000.; 100500.; 102000. ] ->
                let evaluateSum f =
                    evaluate 30 (fun c -> f c 50000 (c.FromDouble(x / 2.)))

                let density =
                    evaluate 30 (fun c -> (gamma c (50000I * c.One) (2I * c.One)).Density(c.FromDouble x))

                [ 100000.; x; evaluateSum poissonTail; evaluateSum poissonHead; density ]
        ]

    let gammaRows =
        observations
            130
            Gamma
            [
                [ 0.01; 1.0 ], [ 1e-100; 1e-10; 0.01; 1.0; 10.0; 100.0 ]
                [ 1000.0; 1.0 ], [ 700.0; 900.0; 1000.0; 1100.0; 1400.0 ]
            ]

    let chiRows =
        observations
            130
            ChiSquared
            [
                [ 0.05 ], [ 1e-100; 1e-10; 0.01; 1.0; 20.0; 100.0 ]
                [ 0.5 ], [ 1e-10; 0.1; 1.0; 10.0; 100.0 ]
                [ 100.0 ], [ 50.0; 80.0; 100.0; 130.0; 200.0 ]
            ]

    let betaRows =
        observations
            135
            Beta
            [
                [ 0.5; 0.5 ], [ 1e-100; 1e-10; 0.3; 0.9; 0.9999999999 ]
                [ 0.5; 100.0 ], [ 1e-100; 1e-10; 0.005; 0.05; 0.3 ]
                [ 100.0; 0.5 ], [ 0.7; 0.95; 0.995; 0.9999999999 ]
                [ 100.0; 100.0 ], [ 0.3; 0.45; 0.5; 0.55; 0.7 ]
                [ 0.2; 0.2 ], [ 1e-100; 1e-10; 0.5; 0.9999999999 ]
                [ 0.2; 500.0 ], [ 1e-100; 1e-10; 0.0001; 0.01; 0.05 ]
                [ 500.0; 0.2 ], [ 0.95; 0.99; 0.9999; 0.9999999999 ]
                [ 500.0; 500.0 ], [ 0.45; 0.48; 0.5; 0.52; 0.55 ]
            ]

    let tRows =
        observations
            280
            Student
            [
                [ 0.05 ], [ -1e+100; -10000000000.0; -10.0; -1.0; 0.5; 100.0 ]
                [ 0.5 ], [ -1e+100; -10000000000.0; -2.0; -0.5; 1.5; 100000.0 ]
                [ 100.0 ], [ -30.0; -3.0; -0.5; 1.0; 4.0; 20.0 ]
                [ 1000.0 ], [ -30.0; -5.0; -1.2; 0.3; 2.0; 10.0 ]
            ]

    let fRows =
        observations
            335
            Fisher
            [
                [ 0.5; 0.5 ], [ 1e-10; 0.001; 0.3; 3.0; 1000.0; 10000000000.0 ]
                [ 0.5; 100.0 ], [ 1e-10; 0.001; 0.3; 3.0; 1000.0; 10000000000.0 ]
                [ 100.0; 0.5 ], [ 1e-10; 0.001; 0.3; 3.0; 1000.0; 10000000000.0 ]
                [ 100.0; 100.0 ], [ 1e-10; 0.001; 0.3; 3.0; 1000.0; 10000000000.0 ]
                [ 1000.0; 0.5 ], [ 1e-10; 0.001; 0.3; 3.0; 1000.0; 10000000000.0 ]
                [ 1000.0; 100.0 ], [ 1e-10; 0.001; 0.3; 3.0; 1000.0; 10000000000.0 ]
                [ 0.5; 1000.0 ], [ 1e-10; 0.001; 0.3; 3.0; 1000.0; 10000000000.0 ]
                [ 100.0; 1000.0 ], [ 1e-10; 0.001; 0.3; 3.0; 1000.0; 10000000000.0 ]
            ]

    section
        "dist-edges"
        [
            emit "gammaEdgeCases" gammaRows
            emit "chiSquaredEdgeCases" (chiRows @ largeChi)
            emit "betaEdgeCases" betaRows
            emit "studentTEdgeCases" tRows
            emit "fisherFEdgeCases" fRows
        ]
