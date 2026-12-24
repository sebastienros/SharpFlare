---
title: Licensing
description: SharpFlare is MIT-licensed; NetWasm's compiler toolchain uses the source-available NetWasm Community License 1.0.
---

SharpFlare and its underlying WebAssembly compiler ([NetWasm](https://www.netwasm.com/)) use **different licenses**. Please review both before adopting SharpFlare in commercial or enterprise environments.

## SharpFlare — MIT License

All original SharpFlare source code, packages (`SharpFlare`, `SharpFlare.Sdk`, `SharpFlare.Templates`), Roslyn source generator, JavaScript host bridge (`sharpflare-host.mjs`), samples, documentation, and artwork are licensed under the permissive **[MIT License](https://github.com/sebastienros/SharpFlare/blob/main/LICENSE)**.

SharpFlare does **not** bundle or redistribute the NetWasm compiler binaries; `SharpFlare.Sdk` references `NetWasm.Sdk` as an external NuGet dependency restored directly by your build environment under NetWasm's own license terms.

> **100% MIT / Apache-2.0 alternative (`net12.0-wasi`):** If your organization requires an exclusively OSI-approved open-source build toolchain, switching your Worker project to `<TargetFramework>net12.0-wasi</TargetFramework>` (on a daily .NET 12 SDK) compiles with Microsoft's official MIT-licensed NativeAOT compiler (`ilc`) and Apache-2.0-with-LLVM-exception `wasi-sdk` instead of NetWasm's compiler.

## NetWasm — Split Licensing Model

NetWasm ([github.com/zion-sati/netwasm](https://github.com/zion-sati/netwasm)) uses a split license separating its **compiler/build tooling** from its **runtime libraries and compiled output**:

:::caution[NetWasm compiler tooling is NOT MIT / OSI open-source]
The NetWasm compiler (`nwc`), MSBuild SDK (`NetWasm.Sdk`), linker, optimizer, and host developer tooling are governed by the **NetWasm Community License 1.0** — a **source-available** license, **not** an OSI-approved open-source license.
:::

### 1. NetWasm Compiler & Developer Tooling (`NetWasm Community License 1.0`)

Applies to `NetWasm.Sdk`, `NetWasm.Compiler.Tasks`, `NetWasm.Toolchain`, `NetWasm.HostTools.*`, and `NetWasm.Hosting.Build`.

**Permitted Free Uses (Section 4):**

- **Personal, non-commercial use** (learning, hobbies, personal projects).
- **Education and academic research** (students, teachers, educational institutions; non-commercial).
- **Qualifying Open-Source Work** (public projects under an OSI-approved license, not producing proprietary deliverables).
- **Evaluation**: internal non-production testing for up to **30 consecutive days**.
- **Qualifying Organizations**: non-government organizations with **fewer than 250 employees** AND **less than USD $10,000,000 in annual gross revenue** (counting all Affiliates together) — free for internal commercial development, production builds, and shipping unlimited applications.
- **Contractors & service providers**: permitted for free only when both the service provider and direct client independently qualify (or hold a commercial license).

**Requires a Commercial License or Sponsors Commercial Grant (Section 5):**

- Any organization with **250 or more employees** OR **USD $10,000,000 or more in annual revenue** (including Affiliates), unless the specific use qualifies as education, open-source work, or 30-day evaluation.
- **Government Entities** (except qualifying public educational institutions).
- **Commercial Offerings**: bundling, hosting, or exposing NetWasm's compilation/developer tooling as part of a commercial product, SDK, IDE, or hosted build service (regardless of organization size or revenue).
- For internal commercial use at larger organizations, NetWasm offers a **Sponsors Commercial Grant** via [GitHub Sponsors (`zion-sati`)](https://github.com/sponsors/zion-sati) (matching Developer count; honor-system with no license keys or telemetry, and perpetual rights for releases published during 12+ months of continuous sponsorship), or a separate written commercial agreement via `zion.sati@netwasm.com`.

### 2. Compiled Output & Runtime Libraries (Permissive: MIT / Apache 2.0)

- **Generated Output (Section 8)**: NetWasm claims **no ownership or license inheritance** over compiled `.wasm` modules or Worker bundles produced from your C# code. You may host, sell, license, and distribute your compiled Cloudflare Workers under any license you choose.
- **Runtime & Hosting Libraries**: `NetWasm.CoreLib`, `NetWasm.Hosting` JavaScript runtime modules, and linked runtime support are licensed under the **MIT License** (with `NetWasmGC` under **Apache 2.0**, and Emscripten/musl/LLVM runtime components under MIT / Apache-2.0-with-LLVM-exception / NCSA).

:::note[Not legal advice]
This summary reflects `NetWasm Community License 1.0` (revised 22 October 2026) shipped with `NetWasm.Sdk 0.18.0-preview.1`. Always review the full `LICENSE.txt` included in the `NetWasm.Sdk` NuGet package or at [github.com/zion-sati/netwasm](https://github.com/zion-sati/netwasm) for authoritative terms.
:::
