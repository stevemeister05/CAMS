using System.Net;

namespace CAMS.Winforms.Authentication;

public interface IRememberedSessionStore
{
	CookieCollection Load();
	void Save(CookieCollection cookies);
	void Clear();
}
