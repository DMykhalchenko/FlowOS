"""The thresholds of the subagent spawn budget, in one place (flowos-ops#3061).

`spawn-budget.py` and its test read these; nothing else carries a copy. Counted per session, per `Agent` call.
Override for one session by the person who launches it: FLOWOS_SPAWN_ASK_AT / FLOWOS_SPAWN_DENY_AT in the environment of
the Claude Code process (a hook cannot be given an environment by the agent it guards).
"""

# From this many spawns in one session the call asks the person first.
ASK_AT = 8

# From this many it is refused: a loop that spawns agents without end costs more than any task it was meant to finish.
DENY_AT = 30

# The tool names the harness gives the spawn call (`Task` is the older name).
TOOL_NAMES = ("Agent", "Task")
