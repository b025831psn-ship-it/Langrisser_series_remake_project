using System.Text.Json;
using Godot;

namespace Langrisser.Game;

/// <summary>A portrait that blinks and keeps its mouth shut (0x060155E4), as in the epilogue.</summary>
public partial class LivingFace : TextureRect
{
    const int Enlarge = 2;
    const double StepTime = 3 / 60.0;

    sealed record Piece(string File, int X, int Y);
    sealed record Movement(Piece?[]? Eyes);
    static readonly Dictionary<string, Movement> Movements = JsonSerializer.Deserialize<Dictionary<string, Movement>>(
        File.ReadAllText(Assets.File("portraits/movement/pieces.json")), new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

    string? _picture;
    double _time;
    /// <summary>0 with open eyes, then half, shut, half and open again.</summary>
    int _stage, _held;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        StretchMode = StretchModeEnum.Keep;
    }

    /// <summary>`foot` is the middle of its lower edge.</summary>
    public void Show(string? picture, Vector2 foot)
    {
        (_picture, _stage, _time) = (picture, 0, 0);
        Visible = picture != null;
        if (picture == null)
            return;
        Paint();
        Size = Texture.GetSize();
        Position = (foot - new Vector2(Size.X / 2, Size.Y)).Round();
    }

    public override void _Process(double delta)
    {
        const int shut = 3, last = 5;
        if (!Visible || _picture == null)
            return;
        int before = _stage;
        for (_time += delta; _time >= StepTime; _time -= StepTime)
        {
            if (_stage == 0)
                _stage = Random.Shared.Next(20) == 0 ? 1 : 0;
            else if (_stage != shut || --_held <= 0)
                _stage = _stage == last ? 0 : _stage + 1;
            if (_stage == shut && _held <= 0)
                _held = Random.Shared.Next(4) + 4;
        }
        if (_stage != before)
            Paint();
    }

    void Paint()
    {
        var eyes = Movements.GetValueOrDefault(_picture!)?.Eyes;
        var piece = eyes?.ElementAtOrDefault(_stage switch { 2 or 4 => 0, 3 => 1, _ => -1 });
        Texture = Assets.Dots($"portraits/{_picture}.png", Enlarge,
            piece == null ? [] : [($"portraits/movement/{piece.File}", new Vector2I(piece.X, piece.Y))]);
    }
}
