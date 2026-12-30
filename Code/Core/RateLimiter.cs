using System;

namespace UnionInventory;

public sealed class RateLimiter
{
	double _tokens = 10, _last;

	/// <summary>Rafale de 10 requêtes, puis 5 par seconde.</summary>
	public bool TryTake( double now )
	{
		_tokens = Math.Min( 10, _tokens + Math.Max( 0, now - _last ) * 5 );
		_last = now;
		if ( _tokens < 1 ) return false;
		_tokens -= 1;
		return true;
	}
}
