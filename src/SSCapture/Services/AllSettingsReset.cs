namespace SSCapture.Services;

internal static class AllSettingsReset
{
    internal static async Task<string?> ApplyAsync(SettingsStore store, IStartupRegistration startup, Func<string?> restart)
    {
        bool releaseOwnedTask;
        byte[]? original;
        try
        {
            var state = await startup.ReadAsync();
            // 有効かつ変更不可なのは、保守補助が所有を照合済みのKotorinToys経由の予約。
            if (!state.Enabled && !state.CanChange)
                return "自動起動の状態を確認できないため初期化しませんでした。 " + state.Detail;
            releaseOwnedTask = state.Enabled && state.CanChange;
            original = store.ReadOriginal();
            store.Save(store.InitialSettings());
        }
        catch (Exception ex) { return "初期設定を保存できませんでした。 " + ex.Message; }

        bool attemptedRelease = false;
        try
        {
            if (releaseOwnedTask)
            {
                attemptedRelease = true;
                if (await startup.SetAsync(false) is { } unlockError) throw new IOException(unlockError);
                if (await startup.ReadAsync() is not { Enabled: false, CanChange: true })
                    throw new IOException("単体の自動起動予約が解除されたことを確認できません。");
            }
            if (restart() is { } restartError) throw new IOException(restartError);
            return null;
        }
        catch (Exception ex)
        {
            var failures = new List<string> { ex.Message };
            try { store.RestoreOriginal(original); }
            catch (Exception restoreError) { failures.Add("設定の復旧に失敗しました。 " + restoreError.Message); }
            if (attemptedRelease)
            {
                try
                {
                    var state = await startup.ReadAsync();
                    if (state is { Enabled: false, CanChange: true })
                    {
                        if (await startup.SetAsync(true) is { } restoreError) throw new IOException(restoreError);
                        state = await startup.ReadAsync();
                    }
                    if (state is not { Enabled: true, CanChange: true })
                        throw new IOException("元の単体予約を確認できません。");
                }
                catch (Exception restoreError) { failures.Add("自動起動の復旧を確認できません。 " + restoreError.Message); }
            }
            return "すべての設定を初期化できませんでした。 " + string.Join(" ", failures);
        }
    }
}
