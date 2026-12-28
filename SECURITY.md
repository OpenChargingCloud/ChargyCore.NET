# Security Policy

The following document gives you an overview on the security policy of the Chargy Transparency Software.

## Supported Versions

The following versions are actively supported for security updates

| Version | Supported          |
| ------- | ------------------ |
| 0.1.x   | :white_check_mark: |

No version has been released yet. Builds of commits up to `fe2d50d` do not compare
every reading shown by a charge transparency record read as JSON with its signed
data. An edited record can therefore show another unit, scale, time or meter, and for
ChargePoint also another value, as validly signed. In OCMF sessions this applies to
the value of the last reading when its signed document was removed. See
[`CHANGELOG.md`](CHANGELOG.md), Security. Please use a later build.

## Reporting a Vulnerability

Please report any vulnerability via the issues of this repository.

Vulnerabilities will be fixes as soon as possible, but remember that this software has to be "certified" by German regulators to become a "lawful" software for the German Eichrecht. This can take days, weeks, months...
