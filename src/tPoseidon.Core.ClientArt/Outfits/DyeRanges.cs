using System.Globalization;

namespace tPoseidon.Core.ClientArt.Outfits;

public readonly record struct DyeRange(int First, int Last)
{
    public int Length => Last - First + 1;
}

public static class DyeRanges
{
    public static DyeRange Hair { get; } = new(208, 255);

    private static readonly string[] Table =
    [
        "111-127 154-159 - - 160-168 - - 128-151 173-191 -",
        "128-136 144-153 - 140-143 176-184 - - 160-171 111-127 -",
        "111-124 137-143 128-134 - 160-174 - - - 144-153 155-159",
        "134-144 146-159 111-132 - 176-197 - - - 160-171 -",
        "140-143 128-138 111-118 - 144-154 - - - 122-127 -",
        "202-207 148-165 111-146 - - - - 191-201 167-189 -",
        "128-137 192-201 - 124-127 111-119 - - 169-191 144-167 -",
        "- 137-143 111-133 - - - - - 144-150 -",
        "111-141 142-153 - 177-188 174-176 - - - 168-173 154-167",
        "111-127 153-157 - - 158-163 - - 128-152 164-171 172-177",
        "150-158 - 123-149 - 111-122 - - 159-176 177-200 -",
        "111-137 - 138-149 - 150-159 - - 160-177 178-197 -",
        "111-121 160-172 134-159 - 122-133 - - - 173-194 -",
        "132-148 - 111-131 - 149-153 - - 154-157 158-176 -",
        "111-117 - 118-155 156-165 - - - 166-172 173-184 -",
        "111-123 133-143 - 124-132 - - - - 150-163 144-149",
        "111-121 - 122-148 - - - - - 149-155 -",
        "111-141 - - 142-155 174-177 - - 178-189 156-173 190-192",
        "111-127 160-175 128-143 - - - - 144-159 176-191 -",
        "111-115 150-175 116-149 - 181-207 - - 176-180 181-207 -",
        "144-155 175-194 156-174 - 111-143 - - - 195-207 -",
        "150-159 140-149 160-172 - 111-139 - - - 173-191 -",
        "- 133-139 111-132 - - - - 140-152 153-167 -",
        "140-163 164-179 111-139 - - - - - 180-197 -",
        "188-195 144-149 111-143 - 150-187 - - - 150-187 -",
        "111-133 165-175 150-164 - 134-149 - - - 176-181 -",
        "118-146 111-117 175-181 182-191 166-174 - - 192-207 151-165 147-150",
    ];

    private static readonly DyeRange?[][] Ranges = Table.Select(row => row.Split(' ').Select(Parse).ToArray()).ToArray();

    public static DyeRange? Of(int characterType, int part) =>
        characterType < 1 || characterType > Ranges.Length || part < 0 || part >= OutfitRules.PartCount ? null : Ranges[characterType - 1][part];

    private static DyeRange? Parse(string text)
    {
        var dash = text.IndexOf('-', StringComparison.Ordinal);
        return dash <= 0 ? null : new DyeRange(int.Parse(text.AsSpan(0, dash), NumberStyles.None, CultureInfo.InvariantCulture), int.Parse(text.AsSpan(dash + 1), NumberStyles.None, CultureInfo.InvariantCulture));
    }
}
