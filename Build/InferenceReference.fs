module Build.InferenceReference

open Build.DecimalReference
open Build.ContinuousReference
open Build.DistributionTables

let private sample = [ 5.; 7.; 8.; 9.; 9.; 10.; 11.; 12.; 14.; 15. ]
let private sleepA = [ 0.7; -1.6; -0.2; -1.2; -0.1; 3.4; 3.7; 0.8; 0.; 2. ]
let private sleepB = [ 1.9; 0.8; 1.1; 0.1; -0.1; 4.4; 5.5; 1.6; 4.6; 3.4 ]

let private row extra f =
    let run digits =
        let c = Precision(digits + extra)
        f c |> List.map c.ToDouble

    let values = run 60

    if values <> run 80 then
        failwith "Inference reference precisions disagree."

    values

// All fixture doubles terminate within 60 decimal places. Keep the sums and
// squared sums as integers and divide only after forming the exact numerator.
let private moments (c: Precision) xs =
    let values = List.map c.FromDouble xs
    let n = bigint values.Length
    let total = List.sum values
    let squares = List.sumBy (fun x -> x * x) values
    n, total / n, (n * squares - total * total) / (n * (n - 1I) * c.One)

let private twoSample pooled (c: Precision) =
    let na, ma, va = moments c sleepA
    let nb, mb, vb = moments c sleepB

    if pooled then
        let df = na + nb - 2I
        let variance = ((na - 1I) * va + (nb - 1I) * vb) / df
        ma - mb, df * c.One, c.Sqrt(variance * (na + nb) / (na * nb))
    else
        let a, b = va / na, vb / nb
        let sum = a + b
        let df = c.Div(c.Mul(sum, sum), c.Mul(a, a) / (na - 1I) + c.Mul(b, b) / (nb - 1I))
        ma - mb, df, c.Sqrt sum

type private Proportion =
    | Wilson
    | ClopperPearson
    | AgrestiCoull
    | Jeffreys

let private proportion method' (c: Precision) alpha (x: int) (n: int) =
    let one = c.One
    let k, count = bigint x, bigint n
    let tail = c.FromDouble alpha / 2I

    match method' with
    | Wilson
    | AgrestiCoull ->
        let z = NormalReference.quantile c (one - tail)
        let z2 = c.Mul(z, z)
        let adjusted = count * one + z2
        let centre = c.Div(k * one + z2 / 2I, adjusted)

        if method' = Wilson then
            let p = k * one / count

            let half =
                c.Mul(c.Div(z * count, adjusted), c.Sqrt(c.Mul(p, one - p) / count + z2 / (4I * count * count)))

            [
                if x = 0 then 0I else centre - half
                if x = n then one else centre + half
            ]
        else
            let half = c.Mul(z, c.Sqrt(c.Div(c.Mul(centre, one - centre), adjusted)))
            [ max 0I (centre - half); min one (centre + half) ]
    | ClopperPearson
    | Jeffreys ->
        let a, b = k * one, (count - k) * one
        let offset = if method' = Jeffreys then one / 2I else 0I
        let quant a b p = (beta c a b).Quantile p

        [
            if x = 0 then
                0I
            else
                quant (a + offset) (b + one - offset) tail
            if x = n then
                one
            else
                quant (a + one - offset) (b + offset) (one - tail)
        ]

let private studentBounds (c: Precision) alpha mean df se =
    let critical = (student c df).Quantile(c.One - c.FromDouble alpha / 2I)
    let half = c.Mul(critical, se)
    [ mean - half; mean + half ]

let intervals () =
    checkHelpers ()

    let proportionTable (name, method') =
        [
            yield "let private " + name + ": struct (float * int * int * float * float)[] ="
            yield "    [|"
            for a, x, n in [ 0.05, 81, 263; 0.05, 0, 20; 0.05, 20, 20; 0.05, 1, 29; 0.01, 81, 263 ] do
                let bounds = row 20 (fun c -> proportion method' c a x n)
                let fields = [ literal a; string x; string n ] @ List.map literal bounds
                yield "        struct (" + String.concat ", " fields + ")"
            yield "    |]"
            yield ""
        ]

    let paired pooled c =
        let mean, df, se = twoSample pooled c
        studentBounds c 0.05 mean df se

    let studentRow a =
        a
        :: row 20 (fun c ->
            let n, m, v = moments c sample
            studentBounds c a m ((n - 1I) * c.One) (c.Sqrt(v / n)))

    section
        "intervals"
        [
            emit "studentIntervalCases" (List.map studentRow [ 0.05; 0.01 ])
            emit
                "knownSigmaIntervalCases"
                [
                    [ 0.05; 3. ]
                    @ row 20 (fun c ->
                        let n, m, _ = moments c sample
                        let z = NormalReference.quantile c (c.One - c.FromDouble 0.05 / 2I)
                        let half = c.Div(3I * z, c.Sqrt(n * c.One))
                        [ m - half; m + half ])
                ]
            emit
                "varianceIntervalCases"
                [
                    0.05
                    :: row 20 (fun c ->
                        let n, _, v = moments c sample
                        let dist = gamma c ((n - 1I) * c.One / 2I) (2I * c.One)
                        let tail = c.FromDouble 0.05 / 2I
                        [ for p in [ c.One - tail; tail ] -> c.Div((n - 1I) * v, dist.Quantile p) ])
                ]
            for entry in
                [
                    "wilsonCases", Wilson
                    "clopperPearsonCases", ClopperPearson
                    "agrestiCoullCases", AgrestiCoull
                    "jeffreysCases", Jeffreys
                ] do
                proportionTable entry
            emit "welchIntervalCases" [ 0.05 :: row 20 (paired false) ]
            emit "pooledIntervalCases" [ 0.05 :: row 20 (paired true) ]
        ]

let private tails (c: Precision) less greater =
    [ less; greater; min c.One (2I * min less greater) ]

let private tTest (c: Precision) mean df se =
    let t = c.Div(mean, se)
    let dist = student c df
    [ t; df ] @ tails c (dist.Cdf t) (dist.Survival t)

let private oneSample xs c =
    let n, m, v = moments c xs
    tTest c m ((n - 1I) * c.One) (c.Sqrt(v / n))

let private fTest (c: Precision) f m n =
    let dist = fisher c (m * c.One) (n * c.One)
    [ f; m * c.One; n * c.One ] @ tails c (dist.Cdf f) (dist.Survival f)

let private anova (groups: int list list) (c: Precision) =
    // A common denominator for every group mean-square term.
    let sizes = groups |> List.map (List.length >> bigint)
    let denominator = List.fold (*) 1I sizes
    let all = List.concat groups |> List.map bigint
    let n, k = bigint all.Length, bigint groups.Length

    let groupSquares =
        List.map2
            (fun (g: int list) size ->
                let sum = List.sumBy (fun (v: int) -> bigint v) g
                sum * sum * (denominator / size))
            groups
            sizes
        |> List.sum

    let within = denominator * List.sumBy (fun x -> x * x) all - groupSquares
    let total = List.sum all
    let between = n * groupSquares - denominator * total * total
    fTest c (c.Div(between * (n - k), n * within * (k - 1I))) (k - 1I) (n - k)

let parametric () =
    checkHelpers ()

    let paired pooled c =
        let m, df, se = twoSample pooled c
        tTest c m df se

    let noise = [| 0.3; -1.2; 2.1; -0.7; 1.5; -2.2; 0.9; -0.4; 1.8; -1.6 |]
    let far = List.init 300 (fun i -> 14. + noise[i % 10])

    let tables =
        [
            emit
                "oneSampleTCases"
                [
                    for xs in [ sleepA; [ -1.2; -2.4; -1.3; -1.3; 0.; -1.; -1.8; -0.8; -4.6; -1.4 ] ] ->
                        row 20 (oneSample xs)
                ]
            emit
                "oneSampleZCases"
                [
                    row 20 (fun c ->
                        let n, m, _ = moments c [ 1. .. 10. ]
                        let z = c.Div(m - 5I * c.One, c.Div(3I * c.One, c.Sqrt(n * c.One)))
                        let sf = NormalReference.survival c
                        z :: tails c (sf (-z)) (sf z))
                ]
            emit "welchCases" [ row 20 (paired false) ]
            emit "pooledCases" [ row 20 (paired true) ]
            emit
                "varianceRatioCases"
                [
                    row 20 (fun c ->
                        let na, _, va = moments c sleepA
                        let nb, _, vb = moments c sleepB
                        fTest c (c.Div(va, vb)) (na - 1I) (nb - 1I))
                ]
            emit
                "anovaCases"
                [
                    row 20 (anova [ [ 6; 8; 4; 5; 3; 4 ]; [ 8; 12; 9; 11; 6; 8 ]; [ 13; 9; 11; 8; 7; 12 ] ])
                ]
            [
                "// a p-value near 1e-300: the 300 values 14 + noise[i % 10] against 0; and groups of unequal sizes"
                ""
            ]
            emit "farTailCases" [ row 320 (oneSample far) ]
            emit
                "anovaUnequalCases"
                [
                    row 20 (anova [ [ 6; 8; 4; 5; 3 ]; [ 8; 12; 9; 11; 6; 8; 10 ]; [ 13; 9; 11 ] ])
                ]
        ]

    String.concat
        "\n"
        ([
            "// ./build.sh reference parametric"
            "// statistic, degrees of freedom (two for the F), then the Less, Greater and TwoSided p-values"
            ""
         ]
         @ List.concat tables)
