"""Check the visible Markdown structure of the changelog before a release."""
from datetime import date
from html import unescape
import re
import unicodedata

from markdown_it import MarkdownIt
from markdown_it.tree import SyntaxTreeNode

from package_checks import require


VERSION = r"[0-9]+\.[0-9]+\.[0-9]+"
COMMENT = re.compile(r"<!--(?!>|->)(?:(?!<!--|--!?>).)*-->", re.S)
TASK_MARKER = re.compile(r"^\[[ xX]\](?=[ \t\n]|$)")


def omit_task_markers(state):
    # A checkbox can begin only the first paragraph of a list item. Match the source
    # before inline parsing so escaped brackets, code spans and links keep their text.
    for index, token in enumerate(state.tokens):
        if (token.type == "inline" and index >= 2
                and state.tokens[index - 1].type == "paragraph_open"
                and state.tokens[index - 2].type == "list_item_open"):
            token.content = TASK_MARKER.sub("", token.content, count=1)


MARKDOWN = MarkdownIt("commonmark").enable("strikethrough")
MARKDOWN.core.ruler.before("inline", "omit_task_markers", omit_task_markers)


def visible_text(node):
    if node.type in ("text", "code_inline"):
        return node.content
    if node.type in ("html_block", "html_inline"):
        # A comment block can also contain visible text after its closing delimiter.
        remainder = COMMENT.sub("", node.content)
        require("<" not in remainder, "Changelog supports Markdown and HTML comments only")
        return unescape(remainder)
    if node.type in ("softbreak", "hardbreak"):
        return " "
    if node.type in ("fence", "code_block", "blockquote", "image"):
        return ""
    separator = " " if node.block and node.type != "inline" else ""
    return separator.join(visible_text(child) for child in node.children)


def label(node):
    text = visible_text(node)
    return " ".join("".join(c for c in text if unicodedata.category(c) != "Cf").split())


def heading_label(heading):
    title = label(heading)
    # Keep a Changelog version labels may have reference links defined at the foot of the file.
    for link in heading.walk():
        if link.type == "link":
            name = label(link)
            if re.fullmatch(rf"{VERSION}|Unreleased", name) and title.startswith(name):
                return "[" + name + "]" + title[len(name):]
    return title


def check_tag(tag, version, changelog):
    require(re.fullmatch(r"v(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)", tag) and tag == "v" + version,
            "Tag and package version differ")
    document = SyntaxTreeNode(MARKDOWN.parse(changelog))
    number = r"v?" + re.escape(version)
    prefix = r"(?:(?:planned|unreleased|release|version)\b[\s:–—-]+)*"
    target = re.compile(rf"^{prefix}(?:\[{number}\]|{number}(?=[\s:(–—]|$))", re.I)
    target_count = 0
    versions = []
    section = []
    in_target = False
    seen_unreleased = False
    for block in document.walk(include_self=False):
        top_level = block.parent is document
        if block.type in ("html_block", "html_inline"):
            visible_text(block)  # Reject raw HTML that could change visibility anywhere in the document.
        if block.type == "heading":
            title = heading_label(block)
            if target.match(title):
                target_count += 1
            require(top_level or not in_target, "Changelog headings in the target release must be at document level")
        if not top_level:
            continue
        if block.type == "heading" and block.tag in ("h1", "h2"):
            in_target = False
            if block.tag == "h2":
                if title == "[Unreleased]" and not versions and not seen_unreleased:
                    seen_unreleased = True
                    continue
                dated = re.fullmatch(rf"\[({VERSION})\] - (\d{{4}}-\d{{2}}-\d{{2}})", title)
                require(dated, "Unexpected or unfinished release heading: " + title)
                require(date.fromisoformat(dated[2]) <= date.today(), "Future changelog date")
                versions.append(dated[1])
                in_target = dated[1] == version
        elif in_target and (block.type == "heading" or label(block)):
            section.append(block)
    require(target_count == 1, "Changelog needs exactly one visible heading for the target release")
    require(versions and versions[0] == version and len(set(versions)) == len(versions),
            "Changelog needs the dated target first and each released version only once")

    if version == "0.1.0":
        headings = [block for block in section if block.type == "heading"]
        require(len(headings) == 1 and headings[0] is section[0] and headings[0].tag == "h3"
                and heading_label(headings[0]) == "Added", "First release must contain only the Added section")
    require(any(label(item) for block in section if block.type == "bullet_list" for item in block.children),
            "Changelog needs a visible release note in a bullet list")
    notes = " ".join(label(block) for block in section)
    require(not re.search(r"\b(TBD|planned|unreleased|unpublished|not yet (published|released)|pending (publication|release))\b",
                          notes, re.I), "Incomplete release notes")
    if version == "0.1.0":
        require(not re.search(r"\b(now|no longer|previously|formerly|used to|fixed|fixes|corrected|resolved|"
                              r"addressed|this removes|this fixes|changed from)\b", notes, re.I),
                "First release notes describe an unpublished transition")
