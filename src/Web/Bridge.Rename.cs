using System.Text.Json.Nodes;

namespace GtaClipNamer;

/// <summary>Onglet Renommer : clips et captures PS5 / OBS.</summary>
public sealed partial class WebBridge
{
    RenameService _rename = null!;

    void RegisterRename()
    {
        _rename = new RenameService(() => _vehicles, () => _matcher, () => Settings) { FfmpegProvider = FFQuiet };
        _rename.Changed += it => Emit("rename.item", RenameDto(it));
        _rename.ListChanged += () => Emit("rename.list", RenameList());
        _rename.Progress += (p, label) => Progress("rename", p, label);
        _rename.Toast += (t, k) => Toast(t, k);

        On("rename.list", _ => RenameList());
        OnAsync("rename.add", async a => await RenameAddAsync(StrList(a, "paths"), Str(a, "source", "manuel")));
        OnAsync("rename.analyze", async a =>
        {
            if (_rename.Busy) { _rename.Stop(); return new { stopped = true }; }
            Settings.RenameAuto = Bool(a, "auto", Settings.RenameAuto); _proj.Save();
            await RenameAnalyzeAsync(Settings.RenameAuto);
            return RenameSummary();
        });
        On("rename.stop", _ => { _rename.Stop(); return null; });
        On("rename.select", a => RenameDetail(Item(a)));
        On("rename.setVehicle", a =>
        {
            var it = Item(a);
            var v = VehicleById(a) ?? throw new BridgeException("VEHICLE", "Véhicule introuvable dans la base.");
            _rename.SetVehicle(it, v);
            return RenameDetail(it);
        });
        On("rename.check", a =>
        {
            var it = Item(a); it.Checked = Bool(a, "on") && !it.Renamed && it.Vehicle != null;
            Emit("rename.item", RenameDto(it));
            return null;
        });
        On("rename.checkAll", a =>
        {
            bool on = Bool(a, "on");
            foreach (var it in _rename.Items) it.Checked = on && !it.Renamed && it.Vehicle != null;
            return RenameList();
        });
        On("rename.validate", a =>
        {
            var it = Item(a);
            if (it.Vehicle == null || it.Renamed) return new { next = (int?)null };
            it.Sure = true;
            _rename.Rename(new[] { it }, quiet: true);
            var next = _rename.Items.Where(i => !i.Renamed && i.Status is "À vérifier" or "Non trouvé" or "Choisi" or "Trouvé")
                                    .OrderBy(i => i.CapturedUtc).FirstOrDefault();
            return new { next = next?.Id };
        });
        On("rename.renameChecked", a =>
        {
            var list = _rename.Items.Where(i => !i.Renamed && i.Vehicle != null && i.Checked).ToList();
            if (list.Count == 0) throw new BridgeException("EMPTY", "Coche les fichiers à renommer (case à gauche).");
            var dup = list.Where(i => !i.IsImage).GroupBy(i => i.Vehicle).Where(g => g.Count() > 1).Select(g => g.Key!.Display + " (clips)").ToList();
            Confirm(a, $"Renommer {list.Count} fichier(s) ?" + (dup.Count > 0 ? "\n\nMême véhicule sur plusieurs clips : " + string.Join(", ", dup) : ""));
            var r = _rename.Rename(list, quiet: false);
            return new { ok = r.Ok, errors = r.Errors };
        });
        On("rename.remove", a => { _rename.Remove((int)Num(a, "id")); return null; });
        On("rename.clear", _ => { _rename.Clear(); return null; });
        On("rename.toVideo", _ =>
        {
            var clips = _rename.Items.Where(i => !i.IsImage && i.Renamed).Select(i => i.Path).ToList();
            if (clips.Count == 0) clips = _rename.Items.Where(i => !i.IsImage && i.Checked).Select(i => i.Path).ToList();
            if (clips.Count == 0) throw new BridgeException("EMPTY", "Aucun clip renommé à envoyer. Renomme d'abord tes clips, ou glisse-les directement dans Montage véhicules.");
            return new { added = VideoAdd(clips) };
        });
        On("rename.exportThumbs", a =>
        {
            var ids = a?["ids"] is JsonArray arr ? arr.Select(x => (int)(x?.GetValue<double>() ?? 0)).ToHashSet() : new HashSet<int>();
            var list = _rename.Items.Where(i => i.IsImage && (ids.Count == 0 || ids.Contains(i.Id))).ToList();
            if (list.Count == 0) throw new BridgeException("EMPTY", "Aucune capture à exporter.");
            var dir = _rename.ExportThumbnails(list);
            return new { dir };
        });
    }

    RenameItem Item(JsonNode? a) => _rename.Get((int)Num(a, "id", -1)) ?? throw new BridgeException("GONE", "Ce fichier n'est plus dans la liste.");

    Task<object?> RenameAddAsync(IReadOnlyList<string> paths, string source)
    {
        var added = _rename.Add(paths, source);
        if (added.Count > 0 && Settings.RenameAuto) _ = RenameAnalyzeAsync(true);
        return Task.FromResult<object?>(new { added = added.Count });
    }

    async Task RenameAnalyzeAsync(bool autoRename)
    {
        Emit("busy", new { scope = "rename", on = true });
        try { await _rename.AnalyzeAsync(autoRename); }
        finally
        {
            Emit("busy", new { scope = "rename", on = false });
            Progress("rename", 0, "", true);
        }
    }

    object RenameSummary() => new
    {
        total = _rename.Items.Count, renamed = _rename.RenamedCount, toCheck = _rename.ToCheck, vehicles = _vehicles.Count, busy = _rename.Busy,
        auto = Settings.RenameAuto,
    };

    object RenameList() => new
    {
        items = _rename.Items.OrderBy(i => i.CapturedUtc).Select(RenameDto).ToList(),
        summary = RenameSummary(),
    };

    object RenameDto(RenameItem it) => new
    {
        id = it.Id,
        file = Path.GetFileName(it.Path),
        path = it.Path,
        isImage = it.IsImage,
        date = it.CapturedUtc.ToLocalTime().ToString("dd/MM HH:mm:ss"),
        status = it.Status,
        sure = it.Sure,
        renamed = it.Renamed,
        @checked = it.Checked,
        vehicle = VehicleId(it.Vehicle),
        vehicleName = it.Vehicle?.Display ?? "",
        set = it.Vehicle?.Set ?? "",
        type = it.Vehicle?.TypeBoth ?? "",
        newName = it.Renamed ? "" : _rename.NewName(it),
        source = it.Source,
        detail = it.Detail,
    };

    object RenameDetail(RenameItem it) => new
    {
        item = RenameDto(it),
        ocr = it.OcrText,
        suggestions = it.Suggestions.Where(v => v != it.Vehicle).Take(5).Select(v => new { id = VehicleId(v), label = $"{v.Display} · {v.Set}" }).ToList(),
        // capture : le fichier lui-même en pleine définition ; clip : la vidéo + l'image d'aperçu de l'analyse
        image = it.IsImage ? MediaUrl(it.Path) : MediaUrl(it.PreviewFile),
        video = it.IsImage ? null : MediaUrl(it.Path),
        summary = RenameSummary(),
    };
}
