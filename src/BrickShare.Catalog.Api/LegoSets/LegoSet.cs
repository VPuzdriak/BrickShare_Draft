using System.ComponentModel.DataAnnotations;

namespace BrickShare.Catalog.Api.LegoSets;

public sealed record LegoSet(
    [Required] string Number,
    [Required] string Name);