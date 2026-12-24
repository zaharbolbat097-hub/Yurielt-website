namespace Yurielt.Web.Data;

public static class AgentOrdering
{
    // Ольга Болбат. Идентификатор сохраняется при редактировании анкеты.
    private const int PinnedAgentId = 1;

    public static IOrderedQueryable<Agent> InTeamOrder(this IQueryable<Agent> agents) =>
        agents.OrderByDescending(agent => agent.Id == PinnedAgentId)
              .ThenBy(agent => agent.Name)
              .ThenBy(agent => agent.Id);
}
