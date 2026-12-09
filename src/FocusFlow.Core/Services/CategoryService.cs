using FocusFlow.Data;
using FocusFlow.Models;

namespace FocusFlow.Services;

public sealed class CategoryService : Notifier
{
    private readonly CategoryRepository _repo;
    private readonly List<Category> _cache = new();
    /// <summary>Set by the composition root: deleting a category reloads tasks (their category becomes NULL via FK).</summary>
    public Action? OnDeleted;

    public CategoryService(CategoryRepository repo) { _repo = repo; _cache.AddRange(repo.FindAll()); }

    public void Reload() { _cache.Clear(); _cache.AddRange(_repo.FindAll()); Fire(); }
    public List<Category> All() => new(_cache);
    public Category? ById(long? id) => id == null ? null : _cache.FirstOrDefault(c => c.Id == id.Value);

    public Category Add(string name, string color)
    {
        var c = new Category(0, name.Trim(), color) { SortOrder = _cache.Count };
        _repo.Insert(c);
        _cache.Add(c);
        Fire();
        return c;
    }

    public void Update(Category c) { _repo.Update(c); Fire(); }

    public void Delete(long id)
    {
        _repo.Delete(id);
        _cache.RemoveAll(c => c.Id == id);
        OnDeleted?.Invoke();
        Fire();
    }
}
