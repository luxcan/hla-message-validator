# HLA Message Validator

A Windows app that joins an HLA federation, checks every object update and interaction against a FOM, and shows each
message that doesn't fit it: which attribute is wrong, why, and the bytes at fault.

It only listens: it never publishes, registers or sends messages of its own.

## What it finds

| Result | Meaning |
|---|---|
| Malformed | A value's bytes don't fit its FOM datatype: too short, bytes left over, an impossible array count, or a variant that selects no alternative. Also a class, attribute or parameter the FOM doesn't have |
| Values not in FOM | A value reads correctly, but isn't one the FOM lists. It can be a sender's own number, or a mistake such as bytes in the wrong order, so it is still an error |
| Missing parameters | An interaction arrived without a parameter its class defines. HLA allows this, so it is kept apart from Malformed |
| Minor | The values read correctly, but padding isn't zero. Most systems ignore it, but a strict one may reject the message. It is counted and listed apart from the errors |
| Not fully checked | The FOM doesn't describe a value well enough, such as an HLA 1.3 `string`, or a `.fed` without its `.omt`. These are counted, and never reported as valid |
| Ignored | Every error in the message is one you chose to ignore for this connection |

## Support

- **Federations:** HLA 1.3 and HLA Evolved (IEEE 1516-2010) on a 64-bit MAK RTI. Tested with MAK RTI 5.0.1.
- **FOMs:** any `.fed` with its `.omt`, or a set of IEEE 1516-2010 modules. The FOM decides which HLA version the app joins with.

An RTI accepts only federates that use its own vendor's library, so another vendor's RTI or IEEE 1516-2025
needs one more listener (see *How it is built*).

## Build

Needs the .NET 10 SDK, the Visual C++ x64 tools, a MAK RTI, and a clone of `hla-fom-lib` beside this folder
(or wherever `LxnHlaFomRoot` points).

```powershell
.\build-listeners.bat
dotnet build HlaMessageValidator.slnx
dotnet test HlaMessageValidator.slnx
.\tests\live\run-live.ps1
```

`build-listeners.bat` uses the RTI in `MAK_RTIDIR`, or `C:\MAK\makRti5.0.1`. `run-live.ps1` tests the listeners against
real federations on a private connection; it needs PowerShell 7 and a clone of the broker test kit beside this folder.

## Use

1. **New connection:** enter the federation's name, add its FOM files, and choose the RID file its other programs use.
   You do this once.
2. **Connect.** The federation must already be running. If the RTI Assistant asks for a connection, choose the federation's.
3. **Click a message** to see all its attributes, with the reason beside each one that is wrong.

Each run is saved as it goes and can be opened again under **Past runs**.

**Known errors.** Choose **Ignore** beside an error you have accepted, so that it doesn't hide new ones. For a value that isn't
in the FOM, you ignore that value only, or every such value of the attribute. A rule counts for one class and one connection.
A message with another error still shows. The total at the top says how many messages were ignored. To stop ignoring an error,
choose that total, or open the connection's **Ignore Rules** tab.

Good to know:

- **The RID file decides the network.** If `RTI_configureConnectionWithRid` is 0 in it, MAK uses the connection chosen in
  the RTI Assistant instead, and the app asks whether that one has an rtiexec.
- **Late joining.** You see only what is sent after you join. **Ask for current values when joining** asks owners to
  send the rest, which adds traffic to the federation.
- **What the RTI hides.** The RTI delivers only classes and members in the federation's own FOM. Where that differs
  from your FOM, a notice at the bottom says so.
- **Senders.** HLA 1.3 never says who sent a message. HLA Evolved says so only if the RTI provides it; MAK
  does with an rtiexec, but not in lightweight mode.
- **Licence.** Without a MAK licence, a federation is limited to two federates, and this app is one of them.
- **Split updates.** The RTI delivers reliable and best-effort attributes separately, so one update can be two messages.

## What is kept, and where

- **Connections and settings:** `config.json`, beside the app.
- **Runs:** `runs.db`, a SQLite file, always beside the app. Copy the app's folder and its runs go with it. The app needs
  to be somewhere you can write to, so not `Program Files`. A run holds its messages with errors, not the valid ones, and
  **a copy of its FOM files**, because an old run can't be decoded without them. Look after that folder as you do the
  FOMs: anyone who can open it can read them. On a shared PC, keep the app in a private folder, such as your user profile.
- **The limit:** after 10,000 messages in one run, further ones are only counted, except that up to 100 of each kind of
  error are always kept. Of minor problems, only the first 100 of each kind are kept.
- **Ignored messages** are counted but not saved, so they can't be brought back later.

## How it is built

| Part | What it does |
|---|---|
| `src/HlaMessageValidator.Core` | Checks messages, runs a listener, saves runs. Decoding is `Lxn.Hla.Fom.Wire`'s |
| `src/HlaMessageValidator.App` | The WPF app |
| `src/HlaMessageValidator.Listeners` | Two small C++ programs, one for each HLA version, that join a federation and report raw bytes |

Each listener is its own process, so an RTI crash can't take the app down. It talks to the app in tab-separated
lines over stdin and stdout (`ListenerProtocol.cs`, `listener_io.h`). Supporting another RTI means writing another
program that speaks those lines; the checking doesn't change.

## Licence

[MIT](LICENSE)
