namespace FlowOS.Modules.Telegram.Application;

public interface ITelegramMessageTemplateResolver
{
    string Resolve(string templateKey, string locale);
}
