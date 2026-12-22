# Runs the official KH2 Client of the user's Archipelago installation without its window.
#
# The launcher hosts Archipelago's own Python and runs this script in it (see ApClient.cs). Nothing in the
# Archipelago folder is changed: the client is the one from the installed kh2.apworld, so updating the
# apworld updates this too. One JSON per line: commands come in through stdin, events go out through stdout.
import json
import os
import sys
import threading

AP = os.environ["KH2AP_ARCHIPELAGO"]
events = sys.stdout
write_lock = threading.Lock()


def emit(event, **data):
    line = json.dumps({"ev": event, **data})
    with write_lock:
        try:
            events.write(line + "\n")
            events.flush()
        except (OSError, ValueError):
            pass   # the launcher is gone; stdin closes too and that ends the client


class Printed:
    """Anything a library prints becomes a log line instead of breaking the JSON."""
    encoding = "utf-8"

    def __init__(self):
        self.rest = ""

    def write(self, text):
        self.rest += text
        while "\n" in self.rest:
            line, self.rest = self.rest.split("\n", 1)
            if line.strip():
                emit("log", text=line.rstrip(), level="debug")
        return len(text)

    def flush(self): pass
    def isatty(self): return False
    def fileno(self): raise OSError("no file")


# What Archipelago's own .exe files set up before running.
sys.stdout = sys.stderr = Printed()
sys.frozen = True
sys.executable = os.path.join(AP, "ArchipelagoLauncher.exe")
sys.argv = [sys.executable, "--nogui"]
os.chdir(AP)
try:
    os.add_dll_directory(os.path.join(AP, "lib"))
except OSError:
    pass

import importlib.machinery
import importlib.util
import logging


class PackedExtensions:
    """Archipelago keeps compiled modules flat in lib, named package.module.cp313-win_amd64.pyd."""
    @staticmethod
    def find_spec(name, path=None, target=None):
        for suffix in importlib.machinery.EXTENSION_SUFFIXES:
            file = os.path.join(AP, "lib", name + suffix)
            if os.path.isfile(file):
                loader = importlib.machinery.ExtensionFileLoader(name, file)
                return importlib.util.spec_from_file_location(name, file, loader=loader)
        return None


sys.meta_path.append(PackedExtensions)


class ToLauncher(logging.Handler):
    # The launcher does these itself, with the room's current port.
    skip = ("... automatically reconnecting", "Please connect to an Archipelago server", "Game Connection lost. trying")

    def emit(self, record):
        try:
            text = record.getMessage()
        except Exception:
            return
        if getattr(record, "NoStream", False) or text.startswith(self.skip) or not text.strip():
            return
        if record.exc_info and record.exc_info[1] is not None and str(record.exc_info[1]) not in text:
            text += f" ({record.exc_info[1]})"
        own = record.name in ("Client", "StreamLog") or started and record.levelno >= logging.ERROR
        emit("log", text=text, level="info" if own else "debug")


started = False   # until then, Archipelago complains about apworlds that have nothing to do with KH2
root = logging.getLogger()
root.setLevel(logging.INFO)
root.addHandler(ToLauncher())

import asyncio
import inspect

import Utils
import CommonClient
from worlds.AutoWorld import AutoWorldRegister

GAME = "Kingdom Hearts 2"


def find_client():
    world = AutoWorldRegister.world_types.get(GAME)
    if world is None:
        raise RuntimeError("NO_KH2_WORLD")
    package = world.__module__
    error = None
    for name in (package + ".ClientStuff.Client", package + ".Client"):
        try:
            module = __import__(name, fromlist=["*"])
        except ModuleNotFoundError as e:
            error = e
            continue
        for value in vars(module).values():
            if inspect.isclass(value) and issubclass(value, CommonClient.CommonContext) \
                    and value.game == GAME and hasattr(module, "launch"):
                version = getattr(world, "world_version", None)
                return module, value, version.as_simple_string() if version and tuple(version) != (0, 0, 0) else ""
    raise RuntimeError(f"NO_KH2_CLIENT {error or ''}")


client, Context, version = find_client()
# The class is changed in place instead of subclassed: its methods call super(KH2Context, self) by name.
base = {name: getattr(Context, name) for name in
        ("on_package", "event_invalid_slot", "event_invalid_game", "connection_closed")}


async def no_autoreconnect(ctx):
    """The official one waits twice as long each time and never looks for a new port."""


CommonClient.server_autoreconnect = no_autoreconnect


def hints_key(ctx):
    return f"_read_hints_{ctx.team}_{ctx.slot}"


def send_hints(ctx):
    out = []
    for h in ctx.stored_data.get(hints_key(ctx)) or []:
        try:
            receiver, finder = h["receiving_player"], h["finding_player"]
            out.append({
                "item": ctx.item_names.lookup_in_slot(h["item"], receiver),
                "location": ctx.location_names.lookup_in_slot(h["location"], finder),
                "receiver": ctx.player_names.get(receiver, str(receiver)),
                "finder": ctx.player_names.get(finder, str(finder)),
                "mine": ctx.slot_concerns_self(receiver),
                "here": ctx.slot_concerns_self(finder),
                "entrance": h.get("entrance") or "",
                "found": bool(h["found"]),
                "status": int(h.get("status") or 0),
                "flags": int(h.get("item_flags") or 0),
            })
        except Exception as e:
            emit("log", text=f"hint: {e!r}", level="debug")
    emit("hints", hints=out)


def send_names(ctx):
    """What can be asked for: for the suggestions while typing a hint."""
    items = {ctx.item_names.lookup_in_game(i, GAME) for i in client_ids("item_name_to_id")}
    missing = {ctx.location_names.lookup_in_game(i, GAME) for i in ctx.missing_locations}
    emit("names", items=sorted(items), locations=sorted(missing))


def client_ids(table):
    world = AutoWorldRegister.world_types[GAME]
    return getattr(world, table).values()


def on_package(ctx, cmd, args):
    base["on_package"](ctx, cmd, args)
    if cmd == "RoomInfo":
        emit("room", seed=args.get("seed_name"))
    elif cmd == "Connected":
        emit("connected", slot=ctx.auth, address=str(ctx.server_address))
        send_names(ctx)
    elif cmd == "Retrieved" and hints_key(ctx) in args["keys"] or cmd == "SetReply" and args["key"] == hints_key(ctx):
        send_hints(ctx)


def on_print_json(ctx, args):
    if ctx.is_uninteresting_item_send(args):
        kind = "Other"
    else:
        kind = args.get("type", "")
    # Pieces with their meaning (player, item...), so the launcher can color them.
    parts = []
    for node in args["data"]:
        text = ctx.rawjsontotextparser([dict(node)])
        what = node.get("type", "text")
        own = False
        if what == "player_id":
            own = ctx.slot_concerns_self(int(node["text"]))
        parts.append({"t": text, "k": what, "f": node.get("flags", 0), "own": own})
    emit("chat", kind=kind, parts=parts)


def refused(name):
    def handler(ctx):
        emit("refused", why=name)
        base[name](ctx)
    return handler


async def connection_closed(ctx):
    try:
        await base["connection_closed"](ctx)
    finally:
        emit("closed", intentional=bool(ctx.disconnected_intentionally))


async def console_input(ctx):
    # Only asked for a missing or wrong password. The launcher asks the player and starts the client again.
    emit("password")
    return await asyncio.Event().wait()


def handle_connection_loss(ctx, message):
    error = sys.exc_info()[1]
    emit("lost", text=message.split(", type /connect")[0], error=str(error or ""))


async def leave(ctx):
    # Disconnecting first saves the seed's progress and frees the loop that waits for the game to open.
    timer = threading.Timer(12, os._exit, (0,))   # never stay behind if something hangs
    timer.daemon = True
    timer.start()
    try:
        await ctx.disconnect()
    finally:
        ctx.exit_event.set()


async def handle(ctx, commands, message):
    kind = message.get("cmd")
    if kind == "connect":
        ctx.server_address = None
        ctx.username = message["slot"]
        ctx.password = message.get("password") or None
        await ctx.connect(message["server"])
    elif kind == "disconnect":
        await ctx.disconnect()
    elif kind == "input":
        commands(message["text"])
    elif kind == "exit":
        await leave(ctx)


async def read_commands(ctx):
    loop = asyncio.get_running_loop()
    queue = asyncio.Queue()

    def reader():
        for line in sys.stdin:
            loop.call_soon_threadsafe(queue.put_nowait, line)
        loop.call_soon_threadsafe(queue.put_nowait, None)

    threading.Thread(target=reader, name="launcher commands", daemon=True).start()
    commands = ctx.command_processor(ctx)
    while True:
        line = await queue.get()
        if line is None:   # the launcher closed: leave too, saving as usual
            await leave(ctx)
            return
        try:
            await handle(ctx, commands, json.loads(line))
        except Exception as e:
            logging.getLogger("Client").error(f"{type(e).__name__}: {e}")


async def report_state(ctx):
    last = None
    while not ctx.exit_event.is_set():
        joined = bool(ctx.server and ctx.slot)
        now = {
            "server": joined,
            "game": bool(getattr(ctx, "kh2connected", False)),
            "points": ctx.hint_points if joined else None,
            "cost": ctx.hint_cost if joined else None,
            "checked": len(ctx.checked_locations) if joined else 0,
            "total": len(ctx.checked_locations | ctx.missing_locations) if joined else 0,
        }
        if now != last:
            emit("state", **now)
            last = now
        await asyncio.sleep(0.5)


def run_cli(ctx):
    global started
    started = True
    ctx.input_task = asyncio.create_task(read_commands(ctx), name="launcher commands")
    ctx.state_task = asyncio.create_task(report_state(ctx), name="launcher state")
    emit("ready", archipelago=Utils.__version__, apworld=version)


Context.on_package = on_package
Context.on_print_json = on_print_json
Context.event_invalid_slot = refused("event_invalid_slot")
Context.event_invalid_game = refused("event_invalid_game")
Context.connection_closed = connection_closed
Context.console_input = console_input
Context.handle_connection_loss = handle_connection_loss
Context.run_cli = run_cli

client.launch()
emit("bye")
