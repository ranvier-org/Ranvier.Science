module Build.Program

open System
open System.IO
open Ranvier.Build
open Ranvier.Build.Recipes
open Ranvier.Build.Tui

let tools = stage "restore tools" { cmd $"dotnet tool restore" }

let npm =
    stage "restore npm packages" {
        if OperatingSystem.IsWindows() then
            cmd $"cmd.exe /d /c npm ci"
        else
            cmd $"npm ci"
    }

let build traced =
    let flag = if traced then "true" else "false"
    stage $"build (traced={flag})" { cmd $"dotnet build Ranvier.Science.slnx -c Release -p:RanvierTrace={flag}" }

let nativeTests traced =
    let flag = if traced then "true" else "false"

    stage $"run .NET tests (traced={flag})" {
        cmd $"dotnet run -c Release -p:RanvierTrace={flag} --project tests/Ranvier.Science.Tests"
    }

let browserTests traced =
    let flag, dir =
        if traced then
            "true", "dist/tests-traced"
        else
            "false", "dist/tests"

    stage $"run JavaScript tests (traced={flag})" {

        stage "compile JavaScript tests" {
            env "RanvierTrace" flag
            cmd $"dotnet fickl tests/Ranvier.Science.Tests.Fable -e .fs.js -o {dir} -c Release"
        }

        if OperatingSystem.IsWindows() then
            cmd $"cmd.exe /d /c npx mocha {dir}/Main.fs.js"
        else
            cmd $"npx mocha {dir}/Main.fs.js"
    }

let tests traced =
    stage (if traced then "traced tests" else "untraced tests") {
        nativeTests traced
        browserTests traced
    }

let guide =
    stage "check guide snippets" {
        proc {
            let! ctx = Proc.context
            ctx.WriteLine(Guide.verify ctx.WorkDir)
        }
    }

let pack traced =
    let flag = if traced then "true" else "false"

    stage $"pack (traced={flag})" {
        for project in [ "Ranvier.Numerics"; "Ranvier.Quantities"; "Ranvier.Statistics" ] do
            cmd $"dotnet pack src/{project} -c Release -p:RanvierTrace={flag} -o artifacts/packages"
    }

let run writer argv =
    runCli argv {
        cliName "build.sh"
        description "Build, test and package the Ranvier science libraries"
        tui
        Release.commands
        Reference.commands writer

        command "benchmark" {
            for mode in [ "check"; "drift" ] do
                command mode {
                    stage ("benchmark " + mode) {
                        Cmd.exec
                            "dotnet"
                            [
                                "run"
                                "-c"
                                "Release"
                                "--project"
                                "bench/Ranvier.Science.Benchmarks"
                                "--"
                                "--" + mode
                            ]
                    }
                }

            command "run" {
                stage "run BenchmarkDotNet" {
                    let! filter = Opt.string "--filter" |> Opt.def "*"
                    and! body = Opt.stringOption "--body"
                    let flags = body |> Option.map (fun b -> [ "--body"; b ]) |> Option.defaultValue []
                    cmd $"dotnet run -c Release --project bench/Ranvier.Science.Benchmarks -- --filter {filter} {flags}"
                }
            }
        }

        command "monitor" {
            command "dev" {
                stage "start the native hot reload host" {
                    cmd $"dotnet run -c Debug --project examples/Monitor/native -- dev"
                }
            }

            command "native" {
                stage "run the native monitor" {
                    let! script = Arg.stringOption "script"

                    let args =
                        script
                        |> Option.map (fun name -> [ "--script"; name ])
                        |> Option.defaultValue []

                    cmd $"dotnet run -c Release --project examples/Monitor/native -- {args}"
                }
            }

            command "build-web" {
                stage "compile browser monitor" {
                    cmd $"dotnet fickl examples/Monitor/web -e .fs.js -o examples/Monitor/web/dist -c Release"
                }
            }

            command "web" {
                stage "run a scripted browser monitor check" {
                    let! script = Arg.string "script"
                    cmd $"node examples/Monitor/web/run.mjs {script}"
                }
            }
        }

        command "tools" { tools }

        command "build" {
            build false
            build true
        }

        command "test" {
            tools
            npm
            tests false
            tests true
            guide
        }

        command "test-dotnet" { nativeTests false }

        command "test-js" {
            tools
            npm
            browserTests false
        }

        command "docs" { guide }

        command "pack" {
            pack false
            pack true
        }

        command "ci" {
            tools
            npm
            build false
            tests false
            guide
            pack false
            build true
            tests true
            pack true
        }

        command "format" {
            tools

            Dotnet.Stages.fantomas
                {
                    Root = Directory.GetCurrentDirectory()
                    Paths = [ "Build" ]
                    BatchMaxChars = Dotnet.DefaultBatchMaxChars
                }
        }
    }

[<EntryPoint>]
let main argv =
    let reportOnly =
        argv |> Array.tryHead = Some "reference"
        && not (
            argv
            |> Array.exists (fun value ->
                List.contains value [ "--help"; "-h"; "--explain"; "--schema"; "--ai"; "--json" ])
        )

    if reportOnly then
        let stdout = Console.Out

        try
            Console.SetOut Console.Error
            run (Some stdout.WriteLine) argv
        finally
            Console.SetOut stdout
    else
        run None argv
