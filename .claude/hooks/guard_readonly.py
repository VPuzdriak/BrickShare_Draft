#!/usr/bin/env python3
"""PreToolUse hook: allow only read-only git, gh and Azure commands.

A guard against mistakes, not a sandbox: a script file that calls git or az
is not inspected.
"""
import json
import os
import re
import shlex
import sys

GIT_READ = {
    "status", "diff", "log", "show", "blame", "rev-parse", "rev-list", "ls-files",
    "ls-tree", "ls-remote", "grep", "describe", "shortlog", "cat-file",
    "merge-base", "check-ignore", "version", "help",
}
GH_READ = {
    "pr": {"view", "list", "diff", "checks", "status"},
    "issue": {"view", "list", "status"},
    "run": {"view", "list", "watch"},
    "workflow": {"view", "list"},
    "repo": {"view", "list"},
}
TERRAFORM_READ = {"init", "validate", "fmt", "plan", "show", "output", "providers", "version", "graph"}
WRAPPERS = {"sudo", "env", "command", "xargs", "time", "nohup", "timeout", "exec", "then", "do", "else", "if", "while", "!"}
SHELLS = {"sh", "bash", "zsh"}
WATCHED = re.compile(r"\b(git|gh|az|azd|terraform|func|docker)\b")


def git_allowed(args):
    while args and args[0].startswith("-"):
        if args[0] in ("-C", "--git-dir", "--work-tree"):
            args = args[2:]
        elif args[0] in ("--no-pager", "--version", "--help"):
            args = args[1:]
        else:
            return False  # -c can define aliases that run anything
    if not args:
        return True
    command, rest = args[0], args[1:]
    if any(a.startswith("--output") for a in rest):
        return False
    if command in GIT_READ:
        return True
    if command == "branch":
        flags = {"-a", "-r", "-v", "-vv", "--all", "--remotes", "--list", "--show-current", "--contains", "--merged", "--no-merged"}
        takes_value = {"--contains", "--merged", "--no-merged", "--list"}
        return all(a in flags or (i > 0 and rest[i - 1] in takes_value) for i, a in enumerate(rest))
    if command == "tag":
        return not rest or rest[0] in ("-l", "--list")
    if command == "remote":
        return not rest or rest[0] in ("-v", "show", "get-url")
    if command in ("worktree", "stash"):
        return bool(rest) and rest[0] in ("list", "show")
    if command == "reflog":
        return not rest or rest[0] == "show" or rest[0].startswith("-")
    if command == "config":
        return bool(rest) and rest[0] in ("--get", "--list", "-l", "get", "list")
    return False


def az_allowed(args):
    if any(a in ("--help", "-h") for a in args):
        return True
    words = []
    for a in args:
        if a.startswith("-"):
            break
        words.append(a)
    if not words:
        return all(a in ("--version",) for a in args)
    verb = words[-1]
    return verb in ("list", "show", "exists", "version", "find") or verb.startswith(("list-", "show-")) or words[:2] == ["graph", "query"]


def check(program, args):
    if program == "git":
        return git_allowed(args)
    if program == "az":
        return az_allowed(args)
    if program == "gh":
        return len(args) >= 2 and args[1] in GH_READ.get(args[0], set())
    if program == "azd":
        return args[:1] == ["version"]
    if program == "terraform":
        rest = [a for a in args if not a.startswith("-chdir")]
        if rest[:1] == ["state"]:
            return rest[1:2] in (["list"], ["show"])
        return not rest or rest[0] in TERRAFORM_READ or rest[0] in ("-version", "-help")
    if program == "func":
        return "publish" not in args
    if program == "docker":
        return "push" not in args and "--push" not in args
    return True


def strip_heredocs(command):
    return re.sub(r"<<-?\s*(['\"]?)(\w+)\1([^\n]*)\n.*?\n\s*\2(?=\n|$)", r"\3", command, flags=re.S)


def segments(command):
    text = strip_heredocs(command).replace("\\\n", " ")
    # Command substitutions run even inside double quotes.
    for inner in re.findall(r"\$\(([^()]*)\)|`([^`]*)`", text):
        yield from segments(inner[0] or inner[1])
    lexer = shlex.shlex(text.replace("\n", " ; "), posix=True, punctuation_chars=True)
    lexer.whitespace_split = True
    current = []
    for token in lexer:
        if token and set(token) <= set(";&|()"):
            yield current
            current = []
        else:
            current.append(token)
    yield current


def blocked(command):
    for words in segments(command):
        while words and (words[0] in WRAPPERS or words[0] == "{" or re.match(r"^\w+=|^-|^\d+[smh]?$", words[0])):
            words = words[1:]
        if not words:
            continue
        program, args = os.path.basename(words[0]), words[1:]
        if program in SHELLS and "-c" in "".join(args[:1]) and len(args) > 1:
            found = blocked(args[1])
        elif program == "eval":
            found = blocked(" ".join(args))
        elif program == "find" and any(a in ("-exec", "-execdir") for a in args):
            found = blocked(shlex.join(args[next(i for i, a in enumerate(args) if a.startswith("-exec")) + 1:]))
        else:
            found = None if check(program, args) else shlex.join(words)
        if found:
            return found
    return None


def main():
    command = json.load(sys.stdin).get("tool_input", {}).get("command", "")
    try:
        found = blocked(command)
    except ValueError:
        found = command if WATCHED.search(command) else None
    if found:
        print(f"Blocked: only read-only git, gh and Azure commands are allowed. Refused: {found}\n"
              "Ask the user to run it.", file=sys.stderr)
        sys.exit(2)


if __name__ == "__main__":
    main()
