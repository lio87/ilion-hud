using IlionHud.Widget.Services;
using Windows.Data.Json;
using Xunit;

namespace IlionHud.WidgetJson.Tests
{
    /// <summary>
    /// The reads the widget makes of the host's answer. Windows.Data.Json throws when a value is
    /// present but is not the type asked for, and one such field emptied every tab on his screen:
    /// the host sends "version": null for a game without ILION installed.
    /// </summary>
    public class JsonReadTests
    {
        private static JsonObject Parse(string json) => JsonObject.Parse(json);

        [Fact]
        public void AStringReads()
        {
            var o = Parse("{\"name\":\"CONTROL\"}");
            Assert.Equal("CONTROL", o.Str("name"));
        }

        [Fact]
        public void AMissingFieldFallsBack()
        {
            var o = Parse("{}");
            Assert.Equal("fallback", o.Str("name", "fallback"));
            Assert.False(o.Bool("running"));
            Assert.Equal(0, o.Num("count"));
            Assert.Null(o.Obj("game"));
            Assert.Null(o.Arr("settings"));
        }

        [Fact]
        public void ANullIsNotAString()
        {
            // The exact shape that broke his screen.
            var o = Parse("{\"version\":null,\"binary\":null}");
            Assert.Equal("", o.Str("version"));
            Assert.Equal("", o.Str("binary"));
        }

        [Fact]
        public void ANullIsNotABoolOrANumber()
        {
            var o = Parse("{\"installed\":null,\"count\":null}");
            Assert.False(o.Bool("installed", false));
            Assert.Equal(0, o.Num("count", 0));
        }

        [Fact]
        public void ANumberIsNotAStringAndAStringIsNotANumber()
        {
            var o = Parse("{\"build\":68,\"label\":\"sixty\"}");
            Assert.Equal("", o.Str("build"));
            Assert.Equal(68, o.Num("build"));
            Assert.Equal(0, o.Num("label", 0));
        }

        [Fact]
        public void BoolsAndNumbersAreTolerant()
        {
            var o = Parse("{\"a\":true,\"b\":1,\"c\":\"true\",\"d\":false}");
            Assert.True(o.Bool("a"));
            Assert.True(o.Bool("b"));
            Assert.True(o.Bool("c"));
            Assert.False(o.Bool("d", true));
            Assert.Equal(1, o.Num("a"));
        }

        [Fact]
        public void ObjectsAndArraysFallBackOnTheWrongType()
        {
            var o = Parse("{\"game\":{\"name\":\"CONTROL\"},\"settings\":[{\"id\":\"a\"}],\"ilion\":null}");
            Assert.NotNull(o.Obj("game"));
            Assert.Equal("CONTROL", o.Obj("game").Str("name"));
            Assert.Single(o.Arr("settings"));
            Assert.Null(o.Obj("ilion"));
            Assert.Null(o.Obj("settings"));
            Assert.Null(o.Arr("game"));
        }

        [Fact]
        public void ANullObjectReadDoesNotThrow()
        {
            JsonObject nothing = null;
            Assert.Equal("", nothing.Str("name"));
            Assert.False(nothing.Bool("running"));
            Assert.Null(nothing.Obj("game"));
        }

        [Fact]
        public void TheHostsAnswerForAGameWithoutIlionRenders()
        {
            // Copied from what the host actually sends for a game it cannot find ILION in, which is
            // the state his Ally was in when the screen came up empty.
            var status = Parse(@"{
                ""host"": ""0.1.0"",
                ""build"": 68,
                ""catalog"": ""bundled"",
                ""gpu"": ""Radeon 780M"",
                ""libraryIssues"": [],
                ""game"": { ""name"": ""CONTROL"", ""platform"": ""Outside a launcher"", ""exe"": ""Control.exe"", ""exeDir"": """", ""running"": true },
                ""variants"": [],
                ""ilion"": { ""installed"": false, ""version"": null, ""binary"": null, ""ambiguous"": false, ""ini"": false },
                ""notes"": []
            }");

            var game = status.Obj("game");
            var ilion = status.Obj("ilion");

            Assert.Equal("CONTROL", game.Str("name", "Game"));
            Assert.Equal("Outside a launcher", game.Str("platform", ""));
            Assert.True(game.Bool("running"));
            Assert.Equal("", game.Str("exeDir"));

            var installed = ilion != null && ilion.Bool("installed", false);
            Assert.False(installed);
            Assert.Equal("", ilion.Str("version"));
            Assert.Equal("", ilion.Str("binary"));
            Assert.Null(status.Obj("safety"));
            Assert.Null(status.Arr("settings"));
            Assert.Equal(68, status.Num("build"));
        }
    }
}
