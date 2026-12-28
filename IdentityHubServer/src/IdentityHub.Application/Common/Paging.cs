namespace IdentityHub.Application.Common;

public static class Paging
{
    public const int MaxPage = 100_000;

    public static int Offset(int page, int pageSize)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);

        var offset = (long)(page - 1) * pageSize;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(offset, int.MaxValue, nameof(page));

        return (int)offset;
    }
}
