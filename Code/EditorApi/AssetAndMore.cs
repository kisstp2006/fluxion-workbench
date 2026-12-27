// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json.Nodes;
using Fluxion.Plugins.Scripting;

namespace Fluxion.Editor.Api;

/// <summary>The two halves of a field that names an asset and may say one more thing of it, <c>{ "picture": "uid://…", "channel": "green" }</c>, as rows of
/// their own. Where the second is as it usually is, the file has the asset's name alone.</summary>
internal sealed class AssetAndMore(FieldRow whole) : IFieldOwner
{
    private const string None = "null";

    private readonly FieldRow _whole = whole;
    private readonly FieldDescription _said = whole.Field.Fields[0];
    private readonly string _at = whole.Holder.Length == 0 ? whole.Field.Key : whole.Holder + "/" + whole.Field.Key;

    public static (FieldRow Asset, FieldRow? More) Of(FieldRow row)
    {
        if (row.Field is not { Shape: FieldShape.Asset, Fields: [var said] }) return (row, null);
        var owner = new AssetAndMore(row);
        return (new(owner, row.Entities, row.Holder, row.Field with { Fields = [] }), new(owner, row.Entities, owner._at, said));
    }

    public string Path => _whole.Owner.Path;
    public ISceneDocument? Scene => _whole.Scene;
    public bool IsLive => _whole.Owner.IsLive;
    public string? Json(Guid key, string path) => PartOf(_whole.Owner.Json(key, _at), path);
    public string? Below(Guid key, string path) => PartOf(_whole.Owner.Below(key, _at), path);
    public IFieldEdit Edit(string name) => new Halves(this, _whole.Owner.Edit(name));

    private bool IsAsset(string path) => path == _at;

    /// <summary>What a class of assets is called in files: <c>Fluxion.Renderer3D.Picture</c> is a <c>picture</c>.</summary>
    private string AssetKey => System.Text.Json.JsonNamingPolicy.SnakeCaseLower.ConvertName((_whole.Field.Of ?? "asset").Split('.')[^1]);

    private string? PartOf(string? json, string path)
    {
        if (json is null) return null;
        if (SceneJson.Read(json) is not JsonObject both) return IsAsset(path) ? json : _said.Default;
        var named = both.FirstOrDefault(member => member.Key != _said.Key).Value;
        return IsAsset(path) ? named is null ? None : SceneJson.Of(named) : both[_said.Key] is { } more ? SceneJson.Of(more) : _said.Default;
    }

    private string Joined(string asset, string? more)
    {
        if (asset == None || more is null or None || JsonTexts.SameValue(more, _said.Default)) return asset;
        return $"{{ \"{AssetKey}\": {asset}, \"{_said.Key}\": {more} }}";
    }

    private sealed class Halves(AssetAndMore owner, IFieldEdit edit) : IFieldEdit
    {
        public void Set(Guid key, string path, string json)
        {
            var now = owner._whole.Owner.Json(key, owner._at) ?? owner._whole.Owner.Below(key, owner._at) ?? None;
            edit.Set(key, owner._at, owner.IsAsset(path) ? owner.Joined(json, owner.PartOf(now, path + "/" + owner._said.Key)) : owner.Joined(owner.PartOf(now, owner._at) ?? None, json));
        }

        public void Remove(Guid key, string path)
        {
            if (owner.IsAsset(path)) edit.Remove(key, owner._at);
            else Set(key, path, owner._said.Default ?? None);
        }

        public void Commit() => edit.Commit();
        public void Cancel() => edit.Cancel();
        public void Dispose() => edit.Dispose();
    }
}
