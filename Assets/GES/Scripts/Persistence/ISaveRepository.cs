using GES.Data;
namespace GES.Persistence
{
    public interface ISaveRepository
    {
        void Save(WorldState state);
        WorldState Load();
    }
}
