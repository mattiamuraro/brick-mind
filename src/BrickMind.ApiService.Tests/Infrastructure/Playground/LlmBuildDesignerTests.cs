using System.Text.Json;
using BrickMind.ApiService.Domain.Playground;
using BrickMind.ApiService.Infrastructure.Playground;
using BrickMind.ApiService.Shared;
using BrickMind.ApiService.Tests.TestDoubles;
using BrickMind.Data.Playground;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace BrickMind.ApiService.Tests.Infrastructure.Playground;

public class LlmBuildDesignerTests
{
    private static readonly DesignDraft Draft = new("Faro", "Un faro.", ["Luce"], "8 x 8", 120, ["Red"]);

    private static readonly DesignRequest Conversation = new(
        [
            new DesignMessage(PlaygroundMessageRole.User, "Vorrei un faro"),
            new DesignMessage(PlaygroundMessageRole.Assistant, "Quanto alto?"),
            new DesignMessage(PlaygroundMessageRole.User, "30 cm")
        ],
        CurrentDraft: null);

    private static LlmBuildDesigner Create(IChatClient chat, PlaygroundOptions? options = null) =>
        new(chat, Options.Create(options ?? new PlaygroundOptions()), NullLogger<LlmBuildDesigner>.Instance);

    [Test]
    public async Task Reply_SendsConversationAndParsesAnswer()
    {
        var chat = new ScriptedChatClient("""{"message":" Che colori? ","readyForDraft":false,"title":" Faro ","draft":null}""");

        var result = await Create(chat).ReplyAsync(Conversation, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Value, Is.EqualTo(new DesignerReply("Che colori?", false, "Faro", null)));
            Assert.That(chat.Messages.Select(m => m.Role), Is.EqualTo(new[] { ChatRole.System, ChatRole.User, ChatRole.Assistant, ChatRole.User }));
            Assert.That(chat.Messages[0].Text, Does.Contain(LlmBuildDesigner.ReplyPrompt));
            Assert.That(chat.Messages[0].Text, Does.Not.Contain("CURRENT DRAFT"));
            Assert.That(chat.Messages[^1].Text, Is.EqualTo("30 cm"));
            Assert.That(chat.Options!.ResponseFormat, Is.InstanceOf<ChatResponseFormatJson>());
        });
    }

    [Test]
    public async Task Reply_DuringIdeation_IgnoresDraftsFromModel()
    {
        var chat = new ScriptedChatClient(
            """{"message":"Ok","readyForDraft":true,"draft":{"title":"X","summary":"Y"}}""");

        var result = await Create(chat).ReplyAsync(Conversation, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Value.ReadyForDraft, Is.True);
            Assert.That(result.Value.Draft, Is.Null);
        });
    }

    [Test]
    public async Task Reply_WithDraft_UsesRefinePromptAndReturnsUpdatedDraft()
    {
        var chat = new ScriptedChatClient(
            """
            {"message":"Ho aggiunto il molo.","readyForDraft":false,"title":"Faro",
             "draft":{"title":"","summary":"Faro con molo.","features":["Molo"," ","molo"],"estimatedPartCount":"150","colors":["Red"]}}
            """);

        var result = await Create(chat).ReplyAsync(Conversation with { CurrentDraft = Draft }, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(chat.Messages[0].Text, Does.Contain(LlmBuildDesigner.RefinePrompt));
            Assert.That(chat.Messages[0].Text, Does.Contain("CURRENT DRAFT:"));
            Assert.That(chat.Messages[0].Text, Does.Contain("\"summary\":\"Un faro.\""));
            Assert.That(result.Value.ReadyForDraft, Is.True, "con una bozza si può sempre procedere");
            Assert.That(result.Value.Draft!.Title, Is.EqualTo("Faro"), "titolo vuoto: resta quello corrente");
            Assert.That(result.Value.Draft.Features, Is.EqualTo(new[] { "Molo" }));
            Assert.That(result.Value.Draft.EstimatedPartCount, Is.EqualTo(150));
        });
    }

    [Test]
    public async Task Reply_WithoutMessage_IsInvalid()
    {
        var result = await Create(new ScriptedChatClient("""{"message":"  "}""")).ReplyAsync(Conversation, CancellationToken.None);

        Assert.That(result.Error, Is.EqualTo(DesignerErrors.InvalidResponse));
    }

    [Test]
    public async Task Draft_ParsesJsonInsideMarkdown()
    {
        var chat = new ScriptedChatClient(
            "Ecco:\n```json\n{\"title\":\"Faro\",\"summary\":\"Un faro.\",\"features\":[\"Luce\"],\"dimensions\":\"8 x 8\",\"estimatedPartCount\":120,\"colors\":[\"Red\"]}\n```");

        var result = await Create(chat).DraftAsync(Conversation, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Draft, Is.EqualTo(Draft).UsingPropertiesComparer());
            Assert.That(result.Value.Sketch, Is.Null, "senza schizzo nessuna anteprima");
            Assert.That(chat.Messages[0].Text, Does.Contain(LlmBuildDesigner.DraftPrompt));
            Assert.That(chat.Messages[0].Text, Does.Contain(LlmBuildDesigner.SceneFormat));
        });
    }

    [Test]
    public async Task Draft_ReturnsTheSketchOfTheDraft()
    {
        var chat = new ScriptedChatClient(
            """
            {"title":"Faro","summary":"Un faro.","sketch":{"baseColor":"Blue","shapes":[
              {"type":"cylinder","x":4,"z":4,"radius":3,"height":8,"color":"White"},{"type":"torus"}]}}
            """);

        var result = await Create(chat).DraftAsync(Conversation, CancellationToken.None);

        var sketch = result.Value.Sketch!;
        Assert.Multiple(() =>
        {
            Assert.That(sketch.Shapes.Single().Type, Is.EqualTo("cylinder"), "solidi sconosciuti scartati");
            Assert.That(sketch.Base, Is.True);
            Assert.That(sketch.BaseColor, Is.EqualTo("Blue"));
        });
    }

    [Test]
    public async Task Reply_DuringIdeation_ReturnsTheSketchWhenTheIdeaIsConcrete()
    {
        var chat = new ScriptedChatClient(
            """
            {"message":"Posso generare la bozza.","readyForDraft":true,"title":"Faro",
             "sketch":{"shapes":[{"type":"box","x":0,"y":0,"z":0,"width":4,"depth":4,"height":6,"color":"Red"}]}}
            """);

        var result = await Create(chat).ReplyAsync(Conversation, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Sketch!.Shapes.Single().Color, Is.EqualTo("Red"));
            Assert.That(chat.Messages[0].Text, Does.Contain(LlmBuildDesigner.SceneFormat));
        });
    }

    [Test]
    public async Task Reply_SketchWithoutValidShapes_IsIgnored()
    {
        var chat = new ScriptedChatClient("""{"message":"Ok","sketch":{"shapes":[{"type":"torus"}]}}""");

        var result = await Create(chat).ReplyAsync(Conversation, CancellationToken.None);

        Assert.That(result.Value.Sketch, Is.Null);
    }

    [Test]
    public async Task Reply_WhileRefining_KeepsTheSketchOnlyWithAChangedDraft()
    {
        const string sketch = """{"shapes":[{"type":"box","width":2,"depth":2,"height":2}]}""";
        var question = new ScriptedChatClient($$"""{"message":"È alto 30 cm.","draft":null,"sketch":{{sketch}}}""");
        var change = new ScriptedChatClient(
            $$"""{"message":"Fatto.","draft":{"title":"Faro","summary":"Più alto."},"sketch":{{sketch}}}""");
        var request = Conversation with { CurrentDraft = Draft };

        var answered = await Create(question).ReplyAsync(request, CancellationToken.None);
        var changed = await Create(change).ReplyAsync(request, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(answered.Value.Sketch, Is.Null);
            Assert.That(changed.Value.Sketch, Is.Not.Null);
        });
    }

    [Test]
    public void NormalizeSketch_KeepsAtMostTheSketchLimit()
    {
        var shapes = Enumerable.Range(0, LlmBuildDesigner.MaxSketchShapes + 5)
            .Select(i => new LlmBuildDesigner.ShapePayload("box", i, 0, 0, 1, 1, 1, null, null, "Red", null, null))
            .ToList();

        var sketch = LlmBuildDesigner.NormalizeSketch(new LlmBuildDesigner.ScenePayload(null, null, null, null, shapes));

        Assert.That(sketch!.Shapes, Has.Count.EqualTo(LlmBuildDesigner.MaxSketchShapes));
    }

    [Test]
    public async Task Build_NormalizesTheComponents()
    {
        var chat = new ScriptedChatClient(
            """
            {"title":"Tazza","scene":{"plan":"Corpo e manico.","baseColor":"Tan","components":[
              {"id":" Corpo ","type":"Cylinder","radius":4,"height":8,"color":"Black","hollow":true,"wall":20},
              {"id":"manico","type":"handle","on":"CORPO","face":"Destra","color":"Reddish Brown"},
              {"id":"logo","type":"logo","on":"corpo","face":"front","pattern":"stella","color":"Yellow"},
              {"id":"coperchio","type":"block","width":8,"depth":8,"height":1,"attach":{"to":"Corpo","side":"sopra","align":"end"}},
              {"type":"teapot"},
              null
            ]}}
            """);

        var result = await Create(chat).BuildAsync(Conversation with { CurrentDraft = Draft }, CancellationToken.None);

        var components = result.Value.Scene.Components!;
        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Scene.Shapes, Is.Empty);
            Assert.That(components.Select(c => c.Type), Is.EqualTo(new[] { "cylinder", "handle", "decal", "block" }));
            Assert.That(components[0].Id, Is.EqualTo("corpo"), "id in minuscolo, così i riferimenti combaciano");
            Assert.That(components[0].Wall, Is.EqualTo(8));
            Assert.That(components[1].On, Is.EqualTo("corpo"));
            Assert.That(components[1].Face, Is.Null, "faccia non valida: il motore usa quella predefinita");
            Assert.That(components[2].Pattern, Is.EqualTo("fill"));
            Assert.That(components[3].Attach, Is.EqualTo(new ComponentAttach("corpo", "top", "end")));
        });
    }

    [Test]
    public void ImpossibleReferences_AreRemovedBeforeTheEngine()
    {
        // Il caso reale: un cubo nero 4x4 "agganciato" a sé stesso, che il motore scartava.
        const string json = """
            {"plan":"A black cube.","base":true,"baseColor":"Dark Bluish Gray","components":[
              {"id":"cube","type":"block","width":4,"depth":4,"height":4,"color":"Black","attach":{"to":"cube","side":"top"}},
              {"id":"lid","type":"block","width":4,"depth":4,"height":1,"color":"Black","attach":{"to":"ghost","side":"top"}},
              {"id":"logo","type":"decal","on":"nothing","face":"front","color":"Yellow"},
              {"id":"top","type":"block","width":2,"depth":2,"height":1,"color":"Red","attach":{"to":"CUBE","side":"top"}}]}
            """;

        var scene = LlmBuildDesigner.NormalizeSketch(LlmBuildDesigner.Parse<LlmBuildDesigner.ScenePayload>(json))!;

        var components = scene.Components!;
        Assert.Multiple(() =>
        {
            Assert.That(components[0].Attach, Is.Null, "un solido non si aggancia a sé stesso");
            Assert.That(components[1].Attach, Is.Null, "riferimento inesistente");
            Assert.That(components[2].On, Is.Null, "la decorazione va sul solido precedente");
            Assert.That(components[3].Attach!.To, Is.EqualTo("cube"), "i riferimenti validi restano");
        });
    }

    [TestCase("checker")]
    [TestCase("Checkerboard")]
    [TestCase("chess")]
    public void CheckerPattern_IsKept(string pattern)
    {
        var json = $$"""
            {"plan":"A chessboard.","base":true,"baseColor":"Black","components":[
              {"id":"board","type":"block","width":8,"depth":8,"height":1,"color":"White"},
              {"id":"squares","type":"decal","on":"board","face":"top","pattern":"{{pattern}}","color":"Black"}]}
            """;

        var scene = LlmBuildDesigner.NormalizeSketch(LlmBuildDesigner.Parse<LlmBuildDesigner.ScenePayload>(json))!;

        Assert.That(scene.Components![1].Pattern, Is.EqualTo("checker"));
    }

    [Test]
    public void PixelDrawingsRepetitionsAndProfiles_AreKeptWithinLimits()
    {
        var longRow = new string('#', 40);
        var json = $$"""
            {"plan":"A sign.","base":true,"baseColor":"White","components":[
              {"id":"Name","type":"letters","axis":"y","color":"Red","pixels":["#.# ","{{longRow}}",null],"repeat":50,"repeatAlong":"X","repeatGap":-3},
              {"id":"flag","type":"pixels","on":"name","face":"top","palette":{"R":"Red","W":" ","BB":"Blue"},"pixels":["  ",""]},
              {"id":"posts","type":"block","width":1,"depth":1,"height":2,"color":"Tan","axis":"y","repeat":0,"repeatAlong":"up"}]}
            """;

        var scene = LlmBuildDesigner.NormalizeSketch(LlmBuildDesigner.Parse<LlmBuildDesigner.ScenePayload>(json))!;

        var (name, flag, posts) = (scene.Components![0], scene.Components[1], scene.Components[2]);
        Assert.Multiple(() =>
        {
            Assert.That(name.Type, Is.EqualTo("profile"));
            Assert.That(name.Axis, Is.EqualTo("y"), "le sagome si possono disegnare viste dall'alto");
            Assert.That(name.Pixels, Is.EqualTo(new[] { "#.#", new string('#', LlmBuildDesigner.MaxPixels), "" }));
            Assert.That(name.Repeat, Is.EqualTo(LlmBuildDesigner.MaxRepeat));
            Assert.That(name.RepeatAlong, Is.EqualTo("x"));
            Assert.That(name.RepeatGap, Is.Zero);
            Assert.That(flag.Type, Is.EqualTo("decal"));
            Assert.That(flag.On, Is.EqualTo("name"), "le decorazioni possono stare su una sagoma");
            Assert.That(flag.Pixels, Is.Null, "un disegno vuoto non è un disegno");
            Assert.That(flag.Palette, Is.EqualTo(new Dictionary<string, string> { ["R"] = "Red" }));
            Assert.That(posts.Axis, Is.Null, "solo le sagome hanno l'asse verticale");
            Assert.That(posts.Repeat, Is.EqualTo(1));
            Assert.That(posts.RepeatAlong, Is.Null);
            Assert.That(scene.Colors(), Does.Contain("Red"));
        });
    }

    [Test]
    public void SceneColors_IncludeThePaletteOfDrawings()
    {
        var scene = new BuildScene([], Components:
        [
            new SceneComponent("block", "board", "White", 8, 8, 1),
            new SceneComponent("decal", "flag", On: "board", Pixels: ["GWR"],
                Palette: new Dictionary<string, string> { ["G"] = "Green", ["R"] = "Red" })
        ]);

        Assert.That(scene.Colors(), Is.EquivalentTo(new[] { "White", "Green", "Red" }));
    }

    [Test]
    public void LeftoverShapes_AreDroppedWhenTheSceneHasComponents()
    {
        // Il caso reale: un faro con un cilindro doppione in "shapes" che portava il modello oltre i 32 bottoncini.
        const string json = """
            {"plan":"A lighthouse.","base":true,"components":[
              {"id":"body","type":"cylinder","radius":2,"height":5,"color":"White"}],
             "shapes":[{"type":"cylinder","x":0,"y":0,"z":0,"radius":2,"height":5,"color":"White"}]}
            """;

        var scene = LlmBuildDesigner.NormalizeSketch(LlmBuildDesigner.Parse<LlmBuildDesigner.ScenePayload>(json))!;

        Assert.Multiple(() =>
        {
            Assert.That(scene.Shapes, Is.Empty);
            Assert.That(scene.Components, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public void TruncatedResponse_KeepsTheCompletePart()
    {
        // Il caso reale del faro: componenti completi, poi il ragionamento ripetuto fino al limite di token.
        const string text = """
            {"description":"Un faro.","difficulty":"Facile","scene":{"base":true,"components":[
              {"id":"cliff","type":"block","width":12,"depth":12,"height":3,"color":"Dark Bluish Gray"},
              {"id":"tower","type":"cylinder","radius":2,"height":10,"color":"White","attach":{"to":"cliff","side":"top"}}],
             "plan":"Il faro è alto. Il faro è alto. Il faro è al
            """;

        var payload = LlmBuildDesigner.Parse<LlmBuildDesigner.BuildPayload>(text)!;
        var scene = LlmBuildDesigner.NormalizeSketch(payload.Scene)!;

        Assert.Multiple(() =>
        {
            Assert.That(payload.Description, Is.EqualTo("Un faro."));
            Assert.That(scene.Components!.Select(c => c.Id), Is.EqualTo(new[] { "cliff", "tower" }));
        });
    }

    [Test]
    public void TruncatedInsideAComponent_DropsOnlyTheUnfinishedOne()
    {
        const string text = """
            {"approach":"Due blocchi.","components":[{"id":"a","type":"block","width":2,"depth":2,"height":2,"color":"Red"},{"id":"b","type":"blo
            """;

        var scene = LlmBuildDesigner.NormalizeSketch(LlmBuildDesigner.Parse<LlmBuildDesigner.ScenePayload>(text))!;

        Assert.That(scene.Components!.Select(c => c.Id), Is.EqualTo(new[] { "a" }));
    }

    [Test]
    public void ComponentWithAWrongField_KeepsTheRest()
    {
        const string json = """
            {"components":[
              {"id":"base","type":"block","width":6,"depth":6,"height":1,"color":"Green"},
              {"id":"tower","type":"cylinder","radius":"big","height":5,"color":"White","attach":"base"},
              "not a component"]}
            """;

        var scene = LlmBuildDesigner.NormalizeSketch(LlmBuildDesigner.Parse<LlmBuildDesigner.ScenePayload>(json))!;

        var tower = scene.Components![1];
        Assert.Multiple(() =>
        {
            Assert.That(scene.Components, Has.Count.EqualTo(2));
            Assert.That(tower.Height, Is.EqualTo(5));
            Assert.That(tower.Radius, Is.Null);
            Assert.That(tower.Attach, Is.Null);
        });
    }

    [Test]
    public void ResponseSchema_BoundsFreeTextAndLeavesComponentsFree()
    {
        var schema = LlmBuildDesigner.ResponseSchema<LlmBuildDesigner.BuildPayload>();

        var scene = schema.GetProperty("properties").GetProperty("scene").GetProperty("properties");
        Assert.Multiple(() =>
        {
            Assert.That(scene.GetProperty("approach").GetProperty("maxLength").GetInt32(), Is.EqualTo(300));
            Assert.That(scene.GetProperty("components").GetProperty("items").EnumerateObject(), Is.Empty,
                "i componenti seguono gli esempi del prompt, non uno schema campo per campo");
            Assert.That(schema.GetProperty("properties").GetProperty("description").GetProperty("maxLength").GetInt32(), Is.EqualTo(800));
            Assert.That(scene.TryGetProperty("shapes", out _), Is.False, "il formato precedente non va proposto al modello");
        });
    }

    [Test]
    public void ABaseAttachedUnderASolidThatStandsOnAnother_GoesBetweenThem()
    {
        // Il caso reale: la base rossa del faro "sotto" il faro, che però poggia sulla scogliera.
        const string json = """
            {"components":[
              {"id":"cliff","type":"block","width":20,"depth":20,"height":5,"color":"Dark Bluish Gray"},
              {"id":"tower","type":"cylinder","radius":2,"height":20,"color":"White","attach":{"to":"cliff","side":"top"}},
              {"id":"base","type":"block","width":6,"depth":6,"height":2,"color":"Red","attach":{"to":"tower","side":"bottom"}},
              {"id":"lamp","type":"block","width":1,"depth":1,"height":1,"color":"Red","on":"tower","face":"front",
               "attach":{"to":"tower","side":"top"}},
              {"id":"logo","type":"decal","color":"Yellow","attach":{"to":"tower","side":"front"}}]}
            """;

        var components = LlmBuildDesigner.NormalizeSketch(LlmBuildDesigner.Parse<LlmBuildDesigner.ScenePayload>(json))!
            .Components!.ToDictionary(c => c.Id!);

        Assert.Multiple(() =>
        {
            Assert.That(components["base"].Attach, Is.EqualTo(new ComponentAttach("cliff")));
            Assert.That(components["tower"].Attach, Is.EqualTo(new ComponentAttach("base")));
            Assert.That(components["lamp"].On, Is.Null, "su un solido \"on\" non ha effetto");
            Assert.That(components["lamp"].Face, Is.Null);
            Assert.That(components["logo"].On, Is.EqualTo("tower"), "su un dettaglio \"attach\" indica il solido");
            Assert.That(components["logo"].Attach, Is.Null);
        });
    }

    [Test]
    public void ASmallSolidOnTheSideOfAnotherAtAHeight_BecomesADecal()
    {
        // Il caso reale: la lampada rossa 1x1 "sul davanti del faro, a 3 mattoncini": come solido restava sospesa.
        const string json = """
            {"components":[
              {"id":"tower","type":"cylinder","radius":2,"height":20,"color":"White"},
              {"id":"lamp","type":"block","width":1,"depth":1,"height":1,"color":"Red","elevation":17,"attach":{"to":"tower","side":"front"}},
              {"id":"wing","type":"block","width":4,"depth":4,"height":3,"color":"Tan","elevation":2,"attach":{"to":"tower","side":"left"}}]}
            """;

        var components = LlmBuildDesigner.NormalizeSketch(LlmBuildDesigner.Parse<LlmBuildDesigner.ScenePayload>(json))!
            .Components!.ToDictionary(c => c.Id!);

        Assert.Multiple(() =>
        {
            Assert.That(components["lamp"].Type, Is.EqualTo("decal"));
            Assert.That(components["lamp"].On, Is.EqualTo("tower"));
            Assert.That(components["lamp"].Face, Is.EqualTo("front"));
            Assert.That(components["lamp"].Elevation, Is.EqualTo(17));
            Assert.That(components["wing"].Type, Is.EqualTo("block"), "un corpo laterale grande resta un solido");
        });
    }

    [Test]
    public void PromptSketch_ShowsOnlyMeaningfulFields()
    {
        var sketch = new BuildScene([], Components:
        [
            new SceneComponent("block", "cliff", "Dark Bluish Gray", 20, 20, 5, Floor: false, OpenTop: false),
            new SceneComponent("cylinder", "tower", "White", Radius: 2, Height: 20, Hollow: true, OpenTop: false,
                Attach: new ComponentAttach("cliff"))
        ]);

        var text = LlmBuildDesigner.PromptSketch(sketch);

        Assert.That(text, Is.EqualTo(
            "{\"base\":true,\"components\":[" +
            "{\"type\":\"block\",\"id\":\"cliff\",\"color\":\"Dark Bluish Gray\",\"width\":20,\"depth\":20,\"height\":5}," +
            "{\"type\":\"cylinder\",\"id\":\"tower\",\"color\":\"White\",\"height\":20,\"radius\":2,\"hollow\":true," +
            "\"openTop\":false,\"attach\":{\"to\":\"cliff\"}}]}"));
    }

    [Test]
    public void SceneWithOnlyDetails_IsNotAScene()
    {
        var details = new List<JsonElement> { JsonSerializer.SerializeToElement(new { type = "decal", color = "Red", on = "x" }) };

        Assert.That(LlmBuildDesigner.NormalizeSketch(new LlmBuildDesigner.ScenePayload(null, null, null, details)), Is.Null);
    }

    [Test]
    public async Task Draft_ReturnsTheDesignSheet()
    {
        var chat = new ScriptedChatClient(
            """
            {"title":"Tazza","summary":"Una tazza.","elements":[
              {"id":"Corpo","description":"Corpo cilindrico cavo","color":"Black"},
              {"id":"manico","description":" "},
              {"id":"corpo","description":"doppione"},
              {"description":"senza id"}]}
            """);

        var result = await Create(chat).DraftAsync(Conversation, CancellationToken.None);

        Assert.That(result.Value.Draft.Elements, Is.EqualTo(new[]
        {
            new DesignElement("corpo", "Corpo cilindrico cavo", "Black"),
            new DesignElement("manico", "manico")
        }));
    }

    [Test]
    public void SceneFormat_ExamplesAreValidScenes()
    {
        var examples = LlmBuildDesigner.SceneFormat
            .Split('\n')
            .SkipWhile(line => !line.StartsWith("Examples:", StringComparison.Ordinal))
            .Aggregate(new List<string>(), (list, line) =>
            {
                if (line.StartsWith("{\"approach\"", StringComparison.Ordinal))
                {
                    list.Add(line);
                }
                else if (list.Count > 0 && !list[^1].EndsWith("]}", StringComparison.Ordinal))
                {
                    list[^1] += line;
                }

                return list;
            });

        Assert.That(examples, Has.Count.EqualTo(6));
        foreach (var example in examples)
        {
            var scene = LlmBuildDesigner.NormalizeSketch(LlmBuildDesigner.Parse<LlmBuildDesigner.ScenePayload>(example));
            var components = scene!.Components!;
            var ids = components.Select(c => c.Id).OfType<string>().ToHashSet();
            Assert.Multiple(() =>
            {
                Assert.That(components, Has.Count.EqualTo(example.Split("\"type\"").Length - 1), "nessun componente scartato");
                Assert.That(components.Select(c => c.On ?? c.Attach?.To).OfType<string>().Distinct(), Is.SubsetOf(ids));
            });
        }
    }

    [Test]
    public void BuildMessages_WithSketch_IncludesTheCurrentSketch()
    {
        var request = Conversation with { Sketch = FakeBuildDesigner.Sketch };

        var messages = LlmBuildDesigner.BuildMessages(request, LlmBuildDesigner.BuildPrompt, new PlaygroundOptions());

        Assert.Multiple(() =>
        {
            Assert.That(messages[0].Text, Does.Contain("CURRENT 3D SKETCH:"));
            Assert.That(messages[0].Text, Does.Contain("\"type\":\"cylinder\""));
        });
    }

    [Test]
    public async Task Reply_ParsesAndCleansTheBrief()
    {
        var chat = new ScriptedChatClient(
            """
            {"brief":{"subject":" Faro ","size":"alto 30 cm","colors":["Red"," ","red","White"],"purpose":"",
            "style":null,"details":["lanterna nera"]},"message":"Rosso e bianco?","readyForDraft":false}
            """);

        var result = await Create(chat).ReplyAsync(Conversation, CancellationToken.None);

        var brief = result.Value.Brief!;
        Assert.Multiple(() =>
        {
            Assert.That(brief.Subject, Is.EqualTo("Faro"));
            Assert.That(brief.Size, Is.EqualTo("alto 30 cm"));
            Assert.That(brief.Colors, Is.EqualTo(new[] { "Red", "White" }));
            Assert.That(brief.Purpose, Is.Null);
            Assert.That(brief.Style, Is.Null);
            Assert.That(brief.Details, Is.EqualTo(new[] { "lanterna nera" }));
        });
    }

    [Test]
    public async Task Reply_WithEmptyBrief_ReturnsNoBrief()
    {
        var chat = new ScriptedChatClient("""{"brief":{"subject":" ","colors":[]},"message":"Cosa costruiamo?"}""");

        var result = await Create(chat).ReplyAsync(Conversation, CancellationToken.None);

        Assert.That(result.Value.Brief, Is.Null);
    }

    [Test]
    public async Task Reply_SendsTheBriefAndEndsTheSystemPromptWithTheNextStep()
    {
        var chat = new ScriptedChatClient("""{"message":"Rosso e bianco, ti va bene?"}""");
        var request = Conversation with { Brief = new DesignBrief("Faro", "alto 30 cm", Details: ["lanterna"]) };

        await Create(chat).ReplyAsync(request, CancellationToken.None);

        var system = chat.Messages[0].Text;
        Assert.Multiple(() =>
        {
            Assert.That(system, Does.Contain(LlmBuildDesigner.BriefHeading));
            Assert.That(system, Does.Contain("- subject: Faro"));
            Assert.That(system, Does.Contain("- size: alto 30 cm"));
            Assert.That(system, Does.Contain("- details: lanterna"));
            Assert.That(system, Does.Not.Contain("- colors:"), "solo ciò che è deciso");
            Assert.That(system, Does.Contain("NEXT STEP: still open: colors."));
            Assert.That(system.TrimEnd(), Does.EndWith("Do not ask about anything in USER DECISIONS."));
        });
    }

    [Test]
    public async Task Reply_WhileRefining_HasNoBriefNorNextStep()
    {
        var chat = new ScriptedChatClient(
            """{"brief":{"subject":"Faro","size":"10 cm","colors":["Red"]},"message":"Fatto.","draft":null}""");
        var request = Conversation with { CurrentDraft = Draft, Brief = new DesignBrief("Faro") };

        var result = await Create(chat).ReplyAsync(request, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Brief, Is.Null);
            Assert.That(chat.Messages[0].Text, Does.Not.Contain(LlmBuildDesigner.BriefHeading));
            Assert.That(chat.Messages[0].Text, Does.Not.Contain("NEXT STEP"));
        });
    }

    [Test]
    public void NextStep_FollowsTheIdeationStage()
    {
        var options = new PlaygroundOptions { WrapUpAfterUserMessages = 2 };
        var essentials = Conversation with { Brief = new DesignBrief("Faro", "30 cm", ["Red"]) };
        var unclear = Conversation with { Brief = new DesignBrief("Faro") };
        var first = Conversation with { Conversation = [Conversation.Conversation[0]] };

        Assert.Multiple(() =>
        {
            Assert.That(LlmBuildDesigner.NextStep(essentials, options), Is.EqualTo(LlmBuildDesigner.EssentialsKnownStep));
            Assert.That(LlmBuildDesigner.NextStep(unclear, options), Does.Contain("gone on for a while").And.Contain("(size, colors)"));
            Assert.That(LlmBuildDesigner.NextStep(first, options), Does.StartWith("NEXT STEP: still open: subject, size, colors."));
        });
    }

    [Test]
    public async Task Draft_UsesTheBriefWithoutNextStep()
    {
        var chat = new ScriptedChatClient("""{"title":"Faro","summary":"Un faro."}""");
        var request = Conversation with { Brief = new DesignBrief("Faro", Colors: ["Red"]) };

        await Create(chat).DraftAsync(request, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(chat.Messages[0].Text, Does.Contain(LlmBuildDesigner.BriefHeading));
            Assert.That(chat.Messages[0].Text, Does.Contain("- colors: Red"));
            Assert.That(chat.Messages[0].Text, Does.Not.Contain("NEXT STEP"));
        });
    }

    [Test]
    public async Task Draft_WithoutSummary_IsInvalid()
    {
        var result = await Create(new ScriptedChatClient("""{"title":"Faro"}""")).DraftAsync(Conversation, CancellationToken.None);

        Assert.That(result.Error, Is.EqualTo(DesignerErrors.InvalidResponse));
    }

    [Test]
    public async Task Build_NormalizesTheScene()
    {
        var chat = new ScriptedChatClient(
            """
            {"title":"Faro","description":"Completo","difficulty":"Media","scene":{"base":false,"baseColor":" Tan ","shapes":[
              {"type":"Box","x":0,"y":0,"z":0,"width":4,"depth":4,"height":"10","color":" Red "},
              {"type":"cylinder","x":2,"z":2,"y":10,"radius":1.5,"height":2,"color":"White","axis":"y"},
              {"type":"box","x":1,"y":0,"z":1,"width":2,"depth":2,"height":9,"carve":true},
              {"type":"roof","width":4,"depth":4,"height":2,"axis":"Z","slopes":false},
              {"type":"torus","radius":3},
              {"x":1},
              null
            ]}}
            """);

        var result = await Create(chat, new PlaygroundOptions { MaxBuildOutputTokens = 9000 })
            .BuildAsync(Conversation with { CurrentDraft = Draft }, CancellationToken.None);

        var model = result.Value;
        Assert.Multiple(() =>
        {
            Assert.That(model.Title, Is.EqualTo("Faro"));
            Assert.That(model.Difficulty, Is.EqualTo("Media"));
            Assert.That(model.Scene.Base, Is.False);
            Assert.That(model.Scene.BaseColor, Is.EqualTo("Tan"));
            Assert.That(model.Scene.Shapes, Is.EqualTo(new[]
            {
                new SceneShape("box", 0, 0, 0, 4, 4, 10, Color: "Red"),
                new SceneShape("cylinder", 2, 10, 2, Height: 2, Radius: 1.5, Color: "White"),
                new SceneShape("box", 1, 0, 1, 2, 2, 9, Carve: true),
                new SceneShape("roof", 0, 0, 0, 4, 4, 2, Axis: "z", Slopes: false)
            }));
            Assert.That(chat.Options!.MaxOutputTokens, Is.EqualTo(9000));
            Assert.That(chat.Messages[0].Text, Does.Contain(LlmBuildDesigner.BuildPrompt));
        });
    }

    [Test]
    public async Task Build_LimitsShapes()
    {
        var shapes = string.Join(",", Enumerable.Range(0, LlmBuildDesigner.MaxSceneShapes + 5)
            .Select(i => $$"""{"type":"box","x":{{i}},"width":1,"depth":1,"height":1,"color":"Red"}"""));
        var chat = new ScriptedChatClient($$$"""{"title":"Faro","scene":{"shapes":[{{{shapes}}}]}}""");

        var result = await Create(chat).BuildAsync(Conversation, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Scene.Shapes, Has.Count.EqualTo(LlmBuildDesigner.MaxSceneShapes));
            Assert.That(result.Value.Scene.Base, Is.True, "base di default");
        });
    }

    [TestCase("""{"title":"Faro","scene":{"shapes":[]}}""")]
    [TestCase("""{"title":"Faro","scene":{"shapes":[{"type":"torus"}]}}""")]
    [TestCase("""{"title":"Faro"}""")]
    [TestCase("non è JSON")]
    [TestCase("")]
    public async Task Build_WithoutUsableShapes_IsInvalid(string response)
    {
        var result = await Create(new ScriptedChatClient(response)).BuildAsync(Conversation, CancellationToken.None);

        Assert.That(result.Error, Is.EqualTo(DesignerErrors.InvalidResponse));
    }

    [Test]
    public async Task OwnedPartsOnly_ListsAvailablePartsInPrompt()
    {
        var chat = new ScriptedChatClient("""{"message":"Ok"}""");
        var request = Conversation with
        {
            AvailableParts =
            [
                new InventoryPart("3001", "Brick 2 x 4", "Red", "C91A09", null, 10),
                new InventoryPart("3020", "Plate 2 x 4", "Black", "05131D", null, 4),
                new InventoryPart("3023", "Plate 1 x 2", "White", null, null, 1)
            ]
        };

        await Create(chat, new PlaygroundOptions { MaxInventoryLines = 2 }).ReplyAsync(request, CancellationToken.None);

        var system = chat.Messages[0].Text;
        Assert.Multiple(() =>
        {
            Assert.That(system, Does.Contain("ONLY parts they already own"));
            Assert.That(system, Does.Contain("3001 | Red | 10 | Brick 2 x 4"));
            Assert.That(system, Does.Contain("3020 | Black | 4 | Plate 2 x 4"));
            Assert.That(system, Does.Not.Contain("3023"), "oltre il limite di righe");
        });
    }

    [Test]
    public async Task OwnedPartsOnly_EmptyCollection_IsStatedExplicitly()
    {
        var chat = new ScriptedChatClient("""{"message":"Ok"}""");

        await Create(chat).ReplyAsync(Conversation with { AvailableParts = [] }, CancellationToken.None);

        Assert.That(chat.Messages[0].Text, Does.Contain("no parts yet"));
    }

    [Test]
    public void BuildMessages_KeepsOnlyRecentHistoryAndAppendsFeedback()
    {
        var request = Conversation with { Feedback = "Usa solo i miei pezzi" };

        var messages = LlmBuildDesigner.BuildMessages(request, "task", new PlaygroundOptions { MaxHistoryMessages = 2 });

        Assert.That(messages.Select(m => m.Text), Is.EqualTo(new[]
        {
            messages[0].Text, "Quanto alto?", "30 cm", "Usa solo i miei pezzi"
        }));
    }

    /// <summary>
    /// Ollama/llama.cpp considera un ultimo messaggio del portale come risposta da continuare e la risposta
    /// strutturata fallisce ("Failed to initialize samplers"): bozza e progetto devono chiudere con un messaggio utente.
    /// </summary>
    [Test]
    public async Task DraftAndBuild_AfterAnAssistantMessage_EndWithTheRequestAsUserMessage()
    {
        var request = Conversation with
        {
            Conversation = [.. Conversation.Conversation, new DesignMessage(PlaygroundMessageRole.Assistant, "Procedo con la bozza.")]
        };
        var draftChat = new ScriptedChatClient("""{"title":"Faro","summary":"Un faro."}""");
        var buildChat = new ScriptedChatClient("""{"title":"Faro","scene":{"shapes":[{"type":"box","width":1,"depth":1,"height":1}]}}""");

        await Create(draftChat).DraftAsync(request, CancellationToken.None);
        await Create(buildChat).BuildAsync(request with { CurrentDraft = Draft }, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(draftChat.Messages[^2].Text, Is.EqualTo("Procedo con la bozza."));
            Assert.That(draftChat.Messages[^1].Role, Is.EqualTo(ChatRole.User));
            Assert.That(draftChat.Messages[^1].Text, Is.EqualTo(LlmBuildDesigner.DraftRequest));
            Assert.That(buildChat.Messages[^1].Role, Is.EqualTo(ChatRole.User));
            Assert.That(buildChat.Messages[^1].Text, Is.EqualTo(LlmBuildDesigner.BuildRequest));
        });
    }

    [Test]
    public async Task Draft_AfterAUserMessage_AddsNothing()
    {
        var chat = new ScriptedChatClient("""{"title":"Faro","summary":"Un faro."}""");

        await Create(chat).DraftAsync(Conversation, CancellationToken.None);

        Assert.That(chat.Messages[^1].Text, Is.EqualTo("30 cm"));
    }

    [Test]
    public void BuildMessages_WithFeedback_TheFeedbackIsTheLastMessage()
    {
        var request = Conversation with
        {
            Conversation = [.. Conversation.Conversation, new DesignMessage(PlaygroundMessageRole.Assistant, "Ecco la bozza.")],
            Feedback = "Fix the scene."
        };

        var messages = LlmBuildDesigner.BuildMessages(request, "task", new PlaygroundOptions(), LlmBuildDesigner.BuildRequest);

        Assert.Multiple(() =>
        {
            Assert.That(messages[^1].Role, Is.EqualTo(ChatRole.User));
            Assert.That(messages[^1].Text, Is.EqualTo("Fix the scene."));
        });
    }

    [Test]
    public async Task ModelUnreachable_ReturnsUnavailable()
    {
        var chat = new ScriptedChatClient(new HttpRequestException("connection refused"));

        var result = await Create(chat).DraftAsync(Conversation, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(DesignerErrors.Unavailable));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Unavailable));
        });
    }

    [Test]
    public async Task EveryModelCall_IsLoggedWithTokensAndFinishReason()
    {
        var logger = new ListLogger<LlmBuildDesigner>();
        var chat = new ScriptedChatClient(new ChatResponse(new ChatMessage(ChatRole.Assistant, """{"message":"Ciao"}"""))
        {
            FinishReason = ChatFinishReason.Stop,
            Usage = new UsageDetails { InputTokenCount = 1200, OutputTokenCount = 40 }
        });

        await new LlmBuildDesigner(chat, Options.Create(new PlaygroundOptions()), logger).ReplyAsync(Conversation, CancellationToken.None);

        var (level, message) = logger.Entries.Single();
        Assert.Multiple(() =>
        {
            Assert.That(level, Is.EqualTo(LogLevel.Information));
            Assert.That(message, Does.Contain("1200 token in ingresso, 40 in uscita"));
            Assert.That(message, Does.Contain("stop"));
        });
    }

    [Test]
    public async Task ResponseCutAtTheTokenLimit_IsSalvagedAndLoggedAsWarning()
    {
        var logger = new ListLogger<LlmBuildDesigner>();
        var chat = new ScriptedChatClient(new ChatResponse(new ChatMessage(ChatRole.Assistant,
            """{"message":"Ecco l'idea.","readyForDraft":true,"title":"Faro","draft":null,"sketch":{"approach":"Il faro è alto. Il faro è alto. Il fa"""))
        {
            FinishReason = ChatFinishReason.Length
        });

        var result = await new LlmBuildDesigner(chat, Options.Create(new PlaygroundOptions()), logger).ReplyAsync(Conversation, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Message, Is.EqualTo("Ecco l'idea."));
            Assert.That(logger.Entries.Single(e => e.Level == LogLevel.Warning).Message, Does.Contain("limite di"));
        });
    }

    [Test]
    public async Task InvalidResponse_IsLoggedOnlyInPart()
    {
        var logger = new ListLogger<LlmBuildDesigner>();
        var chat = new ScriptedChatClient(new string('x', 10_000));

        var result = await new LlmBuildDesigner(chat, Options.Create(new PlaygroundOptions()), logger).ReplyAsync(Conversation, CancellationToken.None);

        var warning = logger.Entries.Single(e => e.Level == LogLevel.Warning).Message;
        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(DesignerErrors.InvalidResponse));
            Assert.That(warning, Does.Contain("10000 caratteri"));
            Assert.That(warning.Length, Is.LessThan(2 * LlmBuildDesigner.LogExcerptLength + 300));
        });
    }

    [Test]
    public async Task ModelTooSlow_ReturnsTimedOut()
    {
        var chat = new ScriptedChatClient(new TaskCanceledException("timeout"));

        var result = await Create(chat).DraftAsync(Conversation, CancellationToken.None);

        Assert.That(result.Error, Is.EqualTo(DesignerErrors.TimedOut));
    }

    [Test]
    public void CallerCancellation_IsNotSwallowed()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var chat = new ScriptedChatClient(new TaskCanceledException());

        Assert.That(
            async () => await Create(chat).ReplyAsync(Conversation, cts.Token),
            Throws.InstanceOf<TaskCanceledException>());
    }
}
