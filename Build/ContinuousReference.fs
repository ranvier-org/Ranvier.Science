module Build.ContinuousReference

open System
open Build.DecimalReference
open Build.DistributionTables
open Build.IncompleteReference

type Distribution =
    {
        Cdf: bigint -> bigint
        Survival: bigint -> bigint
        Density: bigint -> bigint
        Quantile: bigint -> bigint
    }

let private distribution (c: Precision) cdf sf density bounds =
    {
        Cdf = cdf
        Survival = sf
        Density = density
        Quantile =
            fun p ->
                let lo, hi = bounds p

                if p <= c.One / 2I then
                    invert cdf p lo hi
                else
                    invert (fun x -> -sf x) (p - c.One) lo hi
    }

let gamma (c: Precision) k scale =
    let at x = c.Div(x, scale)

    let density x =
        let t = at x
        c.Exp(c.Mul(k - c.One, c.Ln t) - t - GammaReference.lnGamma c k - c.Ln scale)

    let bound _ =
        let kf = c.ToDouble k
        0I, c.FromDouble(10. * (kf + 10. * sqrt kf + 10.) * c.ToDouble scale)

    distribution c (fun x -> gammaP c k (at x)) (fun x -> gammaQ c k (at x)) density bound

let beta (c: Precision) a b =
    let density x =
        c.Exp(
            c.Mul(a - c.One, c.Ln x) + c.Mul(b - c.One, c.Ln(c.One - x))
            - GammaReference.betaLn c a b
        )

    distribution c (betaInc c a b) (fun x -> betaInc c b a (c.One - x)) density (fun _ -> 0I, c.One)

let student (c: Precision) n =
    let half = c.One / 2I

    let cdf t =
        let x = c.Div(n, n + c.Mul(t, t))
        let tail = betaInc c (n / 2I) half x / 2I
        if t < 0I then tail else c.One - tail

    let density t =
        let ratio = c.Div(c.Mul(t, t), n)

        c.Exp(
            -c.Mul((n + c.One) / 2I, c.Ln(c.One + ratio))
            - c.Ln(n) / 2I
            - GammaReference.betaLn c (n / 2I) half
        )

    let bounds p =
        if p <= half then -1000I * c.One, 0I else 0I, 1000I * c.One

    distribution c cdf (fun t -> cdf (-t)) density bounds

let fisher (c: Precision) m n =
    let cdf x =
        let mx = c.Mul(m, x)
        betaInc c (m / 2I) (n / 2I) (c.Div(mx, mx + n))

    let sf x =
        betaInc c (n / 2I) (m / 2I) (c.Div(n, c.Mul(m, x) + n))

    let density x =
        c.Exp(
            c.Mul(m / 2I, c.Ln(c.Div(m, n))) + c.Mul(m / 2I - c.One, c.Ln(x))
            - c.Mul((m + n) / 2I, c.Ln(c.One + c.Div(c.Mul(m, x), n)))
            - GammaReference.betaLn c (m / 2I) (n / 2I)
        )

    distribution c cdf sf density (fun _ -> 0I, 1000I * c.One)

let checkHelpers () =
    let c = Precision 75
    let one = c.One

    let check v =
        if abs v > one / pown 10I 50 then
            failwith "Incomplete beta identity failed."

    for x in [ c.FromDouble 0.3; c.FromDouble 0.8 ] do
        check (betaInc c one one x - x)

    let a, b = c.FromDouble 2.5, c.FromDouble 3.5
    check (betaInc c a b (3I * one / 10I) + betaInc c b a (7I * one / 10I) - one)

let generateWeibull () =
    let variance k sc =
        evaluate 36 (fun c ->
            let a, s = c.FromDouble k, c.FromDouble sc
            let g1 = c.Exp(GammaReference.lnGamma c (c.One + c.Div(c.One, a)))
            let g2 = c.Exp(GammaReference.lnGamma c (c.One + c.Div(2I * c.One, a)))
            c.Mul(c.Mul(s, s), g2 - c.Mul(g1, g1)))

    let variances ks =
        [
            for k in ks do
                for s in [ 1.; 1.7 ] -> [ k; s; variance k s ]
        ]

    let points =
        [ 20., [ 1.2; 1.6; 1.7; 1.8; 2.; 2.2 ]; 1000., [ 1.69; 1.7; 1.7017; 1.705 ] ]

    let tails =
        [
            for k, xs in points do
                for x in xs ->
                    let value =
                        evaluate 90 (fun c ->
                            let y = c.Div(c.FromDouble x, c.FromDouble 1.7)
                            c.Exp(-c.Exp(c.Mul(c.FromDouble k, c.Ln y))))

                    [ k; 1.7; x; value ]
        ]

    section
        "weibull"
        [
            emit "weibullVarianceCases" (variances [ 10.; 100.; 1e4; 1e8 ])
            emit "weibullSurvivalCases" tails
            emit "weibullVarianceBelowTenCases" (variances [ 5.; 9.9 ])
        ]
