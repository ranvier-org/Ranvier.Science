module Build.Reference

open Ranvier.Build

let commands (writeResult: (string -> unit) option) =
    let generators =
        [
            "gamma", "calculate gamma and related special functions", GammaReference.generate
            "normal", "verify normal tails and quantiles", NormalReference.generate
            "lognormal", "verify lognormal tails", NormalReference.lognormal
            "incgamma", "verify regularized incomplete gamma values", IncompleteReference.generateGamma
            "incbeta", "verify regularized incomplete beta values", IncompleteReference.generateBeta
            "weibull", "verify weibull reference values", ContinuousReference.generateWeibull
            "dist-gamma", "verify dist-gamma reference values", ContinuousTables.generateGamma
            "dist-chi-squared", "verify dist-chi-squared reference values", ContinuousTables.generateChiSquared
            "dist-beta", "verify dist-beta reference values", ContinuousTables.generateBeta
            "dist-student-t", "verify dist-student-t reference values", ContinuousTables.generateStudent
            "dist-fisher-f", "verify dist-fisher-f reference values", ContinuousTables.generateFisher
            "dist-regimes", "verify dist-regimes reference values", ContinuousTables.generateRegimes
            "dist-edges", "verify dist-edges reference values", ContinuousTables.generateEdges
            "intervals", "verify confidence interval bounds", InferenceReference.intervals
            "parametric", "verify parametric hypothesis tests", InferenceReference.parametric
            "regression", "verify regression estimates and covariance", RegressionReference.generate
            "discrete", "verify discrete probability tables", DiscreteReference.discrete
            "counts", "verify exact count tests", DiscreteReference.counts
            "ranks", "verify rank statistics", RanksReference.ranks
            "correlation", "verify correlation tests", RanksReference.correlation
            "normal-quantile", "bisect the normal CDF in fixed-point arithmetic", NormalQuantile.calculate
            "zeta", "evaluate zeta by Euler-Maclaurin summation", ZetaReference.generate
            "erf", "evaluate error functions using the Maclaurin series", ErfReference.generate
            "resampling", "calculate Silverman and Scott bandwidth references", ResamplingReference.generate
            "numerics", "generate exact dyadic reference values", NumericsReference.generate
        ]

    command "reference" {
        for name, description, generate in generators do
            command name {
                stage description {
                    proc {
                        let! ctx = Proc.context
                        (Option.defaultValue ctx.WriteLine writeResult) (generate ())
                    }
                }
            }
    }
