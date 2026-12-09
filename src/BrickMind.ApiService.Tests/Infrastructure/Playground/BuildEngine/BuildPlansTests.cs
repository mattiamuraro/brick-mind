using System.Text.Json;
using BrickMind.ApiService.Domain.Playground;
using BrickMind.ApiService.Infrastructure.Playground.BuildEngine;
using BrickMind.ApiService.Tests.TestDoubles;

namespace BrickMind.ApiService.Tests.Infrastructure.Playground.BuildEngine;

public class BuildPlansTests
{
    private static EngineProblem Problem(string code, params (string Key, object Value)[] details) =>
        new(code, "english", details.ToDictionary(d => d.Key, d => JsonSerializer.SerializeToElement(d.Value)));

    [Test]
    public void Compose_KeepsDesignTextsAndTakesPartsAndPositionsFromTheEngine()
    {
        var plan = BuildPlans.Compose(FakeBuildDesigner.Model, FakeBuildEngine.Valid);

        Assert.Multiple(() =>
        {
            Assert.That(plan.Title, Is.EqualTo("Faro"));
            Assert.That(plan.Description, Is.EqualTo("Faro completo."));
            Assert.That(plan.Difficulty, Is.EqualTo("Facile"));
            Assert.That(plan.Dimensions, Is.EqualTo("4 x 2 bottoncini (3,2 x 1,6 cm), alto circa 5,1 cm"));
            Assert.That(plan.PartCount, Is.EqualTo(7));
            Assert.That(plan.Parts[0], Is.EqualTo(new BuildPart("3001", "Brick 2 x 4", "Red", 4, "C91A09")));
            Assert.That(plan.Steps.Select(s => s.Number), Is.EqualTo(new[] { 1, 2, 3 }));
            Assert.That(plan.Placements, Has.Count.EqualTo(7));
            Assert.That(plan.Placements![1], Is.EqualTo(new BuildPlacement("3001", "C91A09", 0, 1, 0, 4, 2, 3, 2)));
            Assert.That(plan.LDraw, Is.EqualTo(FakeBuildEngine.Valid.Build!.Ldraw));
            Assert.That(plan.Warnings, Is.Empty);
        });
    }

    [Test]
    public void Compose_KeepsShapeAndOrientationOfSlopes()
    {
        var slope = new EnginePlacement("3039", 4, "C91A09", 0, 4, 0, 2, 2, 3, false, 1, 3, "slope", "-z");
        var result = FakeBuildEngine.Valid with
        {
            Build = FakeBuildEngine.Valid.Build! with { Placements = [.. FakeBuildEngine.Valid.Build.Placements, slope] }
        };

        var plan = BuildPlans.Compose(FakeBuildDesigner.Model, result);

        Assert.Multiple(() =>
        {
            Assert.That(plan.Placements![^1], Is.EqualTo(new BuildPlacement("3039", "C91A09", 0, 4, 0, 2, 2, 3, 3, "slope", "-z")));
            Assert.That(plan.Placements[0].Shape, Is.EqualTo("box"));
            Assert.That(plan.Placements[0].Facing, Is.Null);
        });
    }

    [Test]
    public void Compose_NumbersTheChunksOfTheSameLayer()
    {
        var parts = FakeBuildEngine.Valid.Build!.Steps[1].Parts;
        var result = FakeBuildEngine.Valid with
        {
            Build = FakeBuildEngine.Valid.Build with
            {
                Steps =
                [
                    new EngineStep(1, "layer", 0, parts),
                    new EngineStep(2, "layer", 0, parts),
                    new EngineStep(3, "attach", 0, parts),
                    new EngineStep(4, "layer", 1, parts)
                ]
            }
        };

        var titles = BuildPlans.Compose(FakeBuildDesigner.Model, result).Steps.Select(s => s.Title);

        Assert.That(titles, Is.EqualTo(new[]
        {
            "Strato 1 (parte 1)", "Strato 1 (parte 2)", "Elementi sospesi, strato 1", "Strato 2"
        }));
    }

    [Test]
    public void StepInstructions_DependOnKindAndCount()
    {
        var one = new[] { new EnginePart("3001", "Brick 2 x 4", 4, "Red", "C91A09", 1) };
        var three = new[] { one[0] with { Quantity = 3 } };

        Assert.Multiple(() =>
        {
            Assert.That(BuildPlans.StepInstructions(new EngineStep(1, "base", -1, one)), Does.Contain("base"));
            Assert.That(BuildPlans.StepInstructions(new EngineStep(2, "layer", 0, one)), Does.StartWith("Aggiungi il pezzo"));
            Assert.That(BuildPlans.StepInstructions(new EngineStep(2, "layer", 0, three)), Does.StartWith("Aggiungi i 3 pezzi"));
            Assert.That(BuildPlans.StepInstructions(new EngineStep(3, "attach", 0, three)), Does.StartWith("Aggancia da sotto i 3 pezzi"));
        });
    }

    [Test]
    public void Localize_TranslatesEveryWarningCode()
    {
        Assert.Multiple(() =>
        {
            Assert.That(BuildPlans.Localize(Problem("color_substituted", ("from", "Pink"), ("to", "Bright Pink"))),
                Is.EqualTo("Il colore Pink non esiste per i mattoncini usati: è stato sostituito con Bright Pink."));
            Assert.That(BuildPlans.Localize(Problem("color_substituted", ("count", 3))), Does.StartWith("3 pezzi hanno un colore diverso"));
            Assert.That(BuildPlans.Localize(Problem("floating_removed", ("count", 4))), Does.Contain("eliminate 4 parti"));
            Assert.That(BuildPlans.Localize(Problem("detached_removed", ("count", 2))), Does.Contain("eliminati 2 pezzi"));
            Assert.That(BuildPlans.Localize(Problem("missing_cells", ("count", 5))), Does.StartWith("5 posizioni"));
            Assert.That(BuildPlans.Localize(Problem("base_unavailable")), Does.Contain("senza base"));
            Assert.That(BuildPlans.Localize(Problem("inventory_ignored", ("count", 9))), Does.StartWith("9 tipi di pezzi"));
            Assert.That(BuildPlans.Localize(Problem("unknown_base_color")), Does.Contain("colore della base"));
            Assert.That(BuildPlans.Localize(new EngineProblem("something_new", "english")), Does.Contain("adattato"));
        });
    }

    [Test]
    public void Feedback_ListsTheProblemsAndThePreviousScene()
    {
        var issues = Enumerable.Range(1, BuildPlans.MaxIssuesInFeedback + 2)
            .Select(i => new EngineProblem("floating_region", $"problem {i}."))
            .ToList();

        var feedback = BuildPlans.Feedback(issues, FakeBuildDesigner.Model.Scene);

        Assert.Multiple(() =>
        {
            Assert.That(feedback, Does.Contain("- problem 1."));
            Assert.That(feedback, Does.Contain($"- problem {BuildPlans.MaxIssuesInFeedback}."));
            Assert.That(feedback, Does.Not.Contain($"- problem {BuildPlans.MaxIssuesInFeedback + 1}."));
            Assert.That(feedback, Does.EndWith(DesignJson.Serialize(FakeBuildDesigner.Model.Scene)));
        });
    }
}
