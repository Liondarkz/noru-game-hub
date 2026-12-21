using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Noru.Infrastructure.Security;
using Noru.Settings;
using Shouldly;

namespace Noru.IntegrationTests;

public class SettingsTests
{
    [Fact]
    public async Task Missing_setting_returns_defaults()
    {
        var (db, _) = await TestDatabase.CreateAsync();
        await using var __ = db;
        var service = new SettingsService(db.Factory, db.Clock, NullLogger<SettingsService>.Instance);

        var appearance = await service.GetAsync<AppearanceSettings>(SettingKeys.Appearance);

        appearance.Accent.ShouldBe("violet");
    }

    [Fact]
    public async Task Saved_settings_persist_across_new_service_instances()
    {
        var (db, _) = await TestDatabase.CreateAsync();
        await using var __ = db;
        var writer = new SettingsService(db.Factory, db.Clock, NullLogger<SettingsService>.Instance);
        await writer.SetAsync(SettingKeys.Appearance, new AppearanceSettings { Accent = "blue", ReduceAnimations = true });
        await writer.SetAsync(SettingKeys.Appearance, new AppearanceSettings { Accent = "magenta", ReduceAnimations = true });

        // A new service (as after an app restart) reads the persisted value.
        var reader = new SettingsService(db.Factory, db.Clock, NullLogger<SettingsService>.Instance);
        var value = await reader.GetAsync<AppearanceSettings>(SettingKeys.Appearance);

        value.Accent.ShouldBe("magenta");
        value.ReduceAnimations.ShouldBeTrue();
        await using var ctx = await db.Factory.CreateDbContextAsync();
        (await ctx.Settings.CountAsync()).ShouldBe(1);
    }

    [Fact]
    public async Task Corrupt_setting_falls_back_to_defaults()
    {
        var (db, _) = await TestDatabase.CreateAsync();
        await using var __ = db;
        await using (var ctx = await db.Factory.CreateDbContextAsync())
        {
            ctx.Settings.Add(new Core.Domain.SettingEntry { Key = SettingKeys.Library, ValueJson = "{not json", UpdatedAt = DateTimeOffset.UtcNow });
            await ctx.SaveChangesAsync();
        }
        var service = new SettingsService(db.Factory, db.Clock, NullLogger<SettingsService>.Instance);

        var library = await service.GetAsync<LibrarySettings>(SettingKeys.Library);

        library.ScanOnStartup.ShouldBeTrue();
    }

    [Fact]
    public async Task Secrets_are_stored_encrypted_and_can_be_removed()
    {
        var (db, _) = await TestDatabase.CreateAsync();
        await using var __ = db;
        var store = new SecretStore(db.Factory, new DpapiSecretProtector(), db.Clock, NullLogger<SecretStore>.Instance);
        const string value = "super-secret-api-key";

        await store.SetAsync("steamgriddb.apikey", value);

        (await store.GetAsync("steamgriddb.apikey")).ShouldBe(value);
        await using (var ctx = await db.Factory.CreateDbContextAsync())
        {
            var raw = await ctx.Secrets.SingleAsync();
            System.Text.Encoding.UTF8.GetString(raw.ProtectedValue).ShouldNotContain(value);
        }
        (await store.RemoveAsync("steamgriddb.apikey")).ShouldBeTrue();
        (await store.HasAsync("steamgriddb.apikey")).ShouldBeFalse();
        (await store.GetAsync("steamgriddb.apikey")).ShouldBeNull();
    }
}
