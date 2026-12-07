# SharpFlare artwork

A white C# sharp (`#`) paired with a glowing golden flare flame over a subtle edge-cloud silhouette, on a rounded violet-to-orange gradient tile representing .NET meeting Cloudflare Workers.

| Asset | Display size | PNG pixels | Use |
| --- | --- | --- | --- |
| [logo.svg](logo.svg) / [logo.png](logo.png) | 512 x 512 | 1024 x 1024 | Square logo; SVG has no font dependency |
| [icon.png](icon.png) | 128 x 128 | 256 x 256 | NuGet package icon |
| [banner.svg](banner.svg) / [banner.png](banner.png) | 1200 x 360 | 2400 x 720 | README and project banner |

SVG files are the editable masters. With Python 3 and `playwright-cli` available, regenerate all PNGs with:

```sh
python3 assets/render.py
```

The artwork is distributed under the repository's [MIT license](../LICENSE).
