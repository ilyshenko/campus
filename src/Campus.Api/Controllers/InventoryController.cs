using Campus.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Campus.Api.Controllers;

[ApiController, Authorize, Route("api")]
public sealed class InventoryController(IInventoryRepository repository) : ControllerBase
{
    [HttpGet("state")]
    public Task<InventorySnapshot> GetState() => repository.GetSnapshotAsync();

    [HttpGet("{entity}")]
    public async Task<IActionResult> GetAll(string entity)
    {
        var state = await repository.GetSnapshotAsync();
        return entity switch {
            "people" => Ok(state.People), "rooms" => Ok(state.Rooms),
            "resources" => Ok(state.Resources), "software" => Ok(state.Software), "events" => Ok(state.Events),
            _ => NotFound(new { error = "Неизвестный раздел" })
        };
    }
    [HttpGet("{entity}/{id:guid}")]
    public async Task<IActionResult> GetById(string entity, Guid id)
    {
        var state = await repository.GetSnapshotAsync();
        object? item = entity switch {
            "people" => state.People.Find(p => p.Id == id), "rooms" => state.Rooms.Find(p => p.Id == id),
            "resources" => state.Resources.Find(p => p.Id == id), "software" => state.Software.Find(p => p.Id == id), _ => null
        };
        return item is null ? NotFound(new { error = "Запись не найдена" }) : Ok(item);
    }
    [HttpPost("{entity}"), Authorize(Roles = "admin")]
    public async Task<IActionResult> Create(string entity, RecordInput input)
    {
        input.Id = null;
        Guid id = await repository.SaveAsync(entity, input);
        return Created($"/api/{entity}/{id}", new { id });
    }
    [HttpPut("{entity}/{id:guid}"), Authorize(Roles = "admin")]
    public async Task<IActionResult> Update(string entity, Guid id, RecordInput input)
    {
        input.Id = id; await repository.SaveAsync(entity, input); return Ok(new { id });
    }
    [HttpDelete("{entity}/{id:guid}"), Authorize(Roles = "admin")]
    public async Task<IActionResult> Delete(string entity, Guid id)
    {
        await repository.DeleteAsync(entity, id); return NoContent();
    }
}
