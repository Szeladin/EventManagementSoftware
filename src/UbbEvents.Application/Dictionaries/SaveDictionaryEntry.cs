using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Dictionaries;

namespace UbbEvents.Application.Dictionaries;

public sealed record DictionaryEntryInput(
    DictionaryKind Kind, int? Id, string NamePl, string? NameEn, int SortOrder, ActivityTypeSections? Sections = null);

[RequiresPermission(Permissions.ManageDictionaries)]
public sealed class SaveDictionaryEntry(IUnitOfWorkFactory units, AccessGuard guard)
{
    public async Task<Result<int>> ExecuteAsync(DictionaryEntryInput input, CancellationToken ct = default)
    {
        await guard.EnsureAsync<SaveDictionaryEntry>(ct);

        await using var work = await units.BeginAsync(ct);
        if (await work.Dictionaries.NameTakenAsync(input.Kind, input.NamePl.Trim(), input.Id, ct))
        {
            return Result.Fail<int>(AppErrors.DuplicateName);
        }

        DictionaryEntry? entry = null;
        if (input.Id is int id)
        {
            entry = await work.Dictionaries.FindAsync(input.Kind, id, ct);
            if (entry is null)
            {
                return Result.Fail<int>(AppErrors.NotFound);
            }
        }

        var result = await work.ApplyAsync(
            () =>
            {
                if (entry is null)
                {
                    entry = DictionaryEntry.Create(input.Kind, input.NamePl, input.NameEn, input.SortOrder);
                    work.Dictionaries.Add(entry);
                }
                else
                {
                    entry.Update(input.NamePl, input.NameEn, input.SortOrder);
                }

                if (entry is ActivityType type && input.Sections is { } sections)
                {
                    type.SetFormSections(sections.HasSchedule, sections.HasParticipantLimit);
                }
            },
            ct);
        return result.Succeeded ? Result.Ok(entry!.Id) : Result.Fail<int>(result.Error!);
    }
}
