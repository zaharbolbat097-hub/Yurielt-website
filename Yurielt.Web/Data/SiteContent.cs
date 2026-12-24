namespace Yurielt.Web.Data;

public sealed class SiteContent
{
    public const int SingletonId = 1;

    public int Id { get; set; } = SingletonId;
    public int Revision { get; set; }
    public string HeroRegion { get; set; } = "Гродно и область";
    public string HeroHeading { get; set; } = "Недвижимость";
    public string HeroAccent { get; set; } = "для жизни";
    public string CallbackHeading { get; set; } = "Обсудим ваш объект?";
    public string CallbackText { get; set; } = "Оставьте контакты для обратного звонка.";
    public string AboutHeading { get; set; } = "Агентство «Юриэлт»";
    public string AboutText { get; set; } = "Помогаем покупать, продавать и сдавать недвижимость. Сопровождаем клиентов от выбора объекта до оформления сделки.";
}
