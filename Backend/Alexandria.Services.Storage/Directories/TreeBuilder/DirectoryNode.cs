namespace Alexandria.Services.Storage.Directories.TreeBuilder;

public class DirectoryNode
{
    public Guid? Id { get; set; }
    public string Name { get; set; }
    public string FullPath { get; set; }
    public Guid? ParentId { get; set; }
    public Dictionary<string, DirectoryNode> Children { get; set; }

    public DirectoryNode(string name, string fullPath, Guid? parentId = null, Guid? id = null, bool isRoot = false)
    {
        if (isRoot)
            Id = null;
        else
            Id = id ?? Guid.NewGuid();

        Name = name;
        FullPath = fullPath;
        ParentId = parentId;
        Children = [];
    }

    /// <summary>Makes the node stand for a folder that already exists.</summary>
    public void UseExisting(Guid id)
    {
        Id = id;

        foreach (var child in Children.Values)
            child.ParentId = id;
    }
}