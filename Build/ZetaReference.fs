module Build.ZetaReference

open System
open System.Globalization
open System.Numerics

let private reduced (n: bigint) d =
    let gcd = BigInteger.GreatestCommonDivisor(n, d)
    n / gcd, d / gcd

let bernoulli count =
    let work = Array.create (count + 1) (0I, 1I)

    Array.init (count + 1) (fun m ->
        work[m] <- (1I, bigint (m + 1))

        for j in m .. -1 .. 1 do
            let a, b = work[j - 1]
            let c, d = work[j]
            work[j - 1] <- reduced (bigint j * (a * d - c * b)) (b * d)

        work[0])

let generate () =
    let scale = NormalQuantile.scale
    let pi = NormalQuantile.scaledPi ()
    let numbers = bernoulli 50

    let factorial (n: int) =
        Seq.fold (*) 1I (seq { 1I .. bigint n })

    let sum (n: int) (limit: int) =
        let last = bigint limit
        let mutable value = 0I

        for k in 1 .. limit - 1 do
            value <- value + scale / BigInteger.Pow(bigint k, n)

        value <-
            value
            + scale / (bigint (n - 1) * BigInteger.Pow(last, n - 1))
            + scale / (2I * BigInteger.Pow(last, n))

        let mutable rising = bigint n

        for j in 1..25 do
            if j > 1 then
                rising <- rising * bigint (n + 2 * j - 3) * bigint (n + 2 * j - 2)

            let a, b = numbers[2 * j]

            value <-
                value
                + (scale * a * rising)
                  / (b * factorial (2 * j) * BigInteger.Pow(last, n + 2 * j - 1))

        value

    let lines = ResizeArray<string>()
    lines.Add("// ./build.sh reference zeta")
    lines.Add("")
    lines.Add("// zeta(n), n = 2..30:")
    lines.Add("let private zetaValues: float[] =")
    lines.Add("    [|")

    for n in 2..30 do
        let result = sum n 40
        let tolerance = scale / BigInteger.Pow(10I, 55)

        if abs (result - sum n 50) > tolerance then
            failwith ("Euler-Maclaurin endpoints disagree for zeta(" + string n + ")")

        if n % 2 = 0 then
            let a, b = numbers[n]
            let sign = if (n / 2) % 2 = 1 then 1I else -1I

            let closed =
                sign * a * BigInteger.Pow(2I * pi, n)
                / (2I * b * factorial n * BigInteger.Pow(scale, n - 1))

            if abs (result - closed) > tolerance * result / scale then
                failwith ("Bernoulli closed form disagrees for zeta(" + string n + ")")

        let digits = result.ToString(CultureInfo.InvariantCulture).PadLeft(81, '0')

        let rounded =
            Double.Parse(digits.Insert(digits.Length - 80, "."), CultureInfo.InvariantCulture)

        lines.Add(
            "        "
            + rounded.ToString("R", CultureInfo.InvariantCulture)
            + " // "
            + string n
        )

    lines.Add("    |]")
    String.concat "\n" lines
