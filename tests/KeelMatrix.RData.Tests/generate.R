# Run from the repository root with R 4.6.2. All inputs are constructed here.
stopifnot(as.character(getRversion()) == "4.6.2")
out <- Sys.getenv("RDATA_FIXTURE_DIR", "tests/KeelMatrix.RData.Tests/Fixtures")
dir.create(out, showWarnings = FALSE)
observations <- data.frame(x = c(1, NA_real_, NaN), g = factor(c("a", "b", "a")))
grid <- matrix(c(1L, NA, -2L, 4L, 5L, 6L), 2, 3,
               dimnames = list(rows = c("a", "b"), cols = c("u", "v", "w")))
flags <- structure(c(TRUE, FALSE, NA), names = c("dup", "dup", ""))
labels <- c("", NA_character_, enc2utf8("\u96ea"), iconv("\u00e9", to = "latin1"))
categories <- ordered(c(NA, "c", "b"), levels = c("b", "c", NA), exclude = NULL)
is.na(categories)[2] <- TRUE
calendar <- structure(c(1L, NA_integer_), class = "Date")
instants <- structure(c(-0.5, Inf), class = c("POSIXct", "POSIXt"), tzone = "UTC")
empty <- data.frame(id = integer(), text = character())
empty_grid <- matrix(character(), 0, 3)
rows <- data.frame(v = c(4, 8), row.names = c("first", "second"))
explicit <- data.frame(v = c(7L, 9L))
attr(explicit, "row.names") <- c(NA_integer_, 2L)
seq_down <- 5L:1L
fields <- c("observations", "grid", "flags", "labels", "categories", "calendar",
            "instants", "empty", "empty_grid", "rows", "explicit", "seq_down")
for (v in 2:3) for (zip in c(FALSE, TRUE)) {
    suffix <- paste0("-v", v, if (zip) "-gzip" else "-plain")
    save(list = fields, file = file.path(out, paste0("workspace", suffix, ".rda")),
         version = v, compress = zip)
    saveRDS(observations, file.path(out, paste0("observations", suffix, ".rds")),
            version = v, compress = zip)
}
# Read back the actual output in R before recording the expected results.
e <- new.env(parent = emptyenv())
ordered_names <- load(file.path(out, "workspace-v3-gzip.rda"), envir = e)
stopifnot(identical(ordered_names, fields))
for (name in fields) stopifnot(identical(get(name, e), get(name)))
writeLines(c(R.version.string, paste("objects", paste(ordered_names, collapse = "|")),
    paste("double-words", paste(format(writeBin(e$observations$x, raw(), endian = "big")), collapse = "")),
    paste("factor-codes", paste(as.integer(e$categories), collapse = "|")),
    paste("grid-column-major", paste(as.integer(e$grid), collapse = "|")),
    paste("seq-down", paste(e$seq_down, collapse = "|"))), file.path(out, "expected.txt"))

# Save the wrapped object before inspecting it: R may materialize it during comparisons.
vectors <- list(integer=c(2L, 4L), double=c(2.5, 4.5), logical=c(FALSE, TRUE), character=c("a", "b"))
for (type in names(vectors)) {
    make <- function(form) {
        v <- vectors[[type]]
        names(v) <- c("a", "b")
        if (form == "plain") return(v)
        w <- .Internal(wrap_meta(v, 1L, 1L))
        if (form == "renamed") names(w) <- c("b", "c")
        if (form == "unnamed") names(w) <- NULL
        w
    }
    for (form in c("plain", "wrapped", "renamed", "unnamed")) {
        path <- file.path(out, paste(type, form, "rds", sep="."))
        saveRDS(make(form), path, version=3, compress=FALSE)
        stopifnot(identical(readRDS(path), make(form)))
    }
}
sorted <- function() sort(c(a=2.5, b=4.5), method="radix")
score <- sorted()
path <- file.path(out, "sorted.rda")
save(score, file=path, version=3, compress=FALSE)
e <- new.env()
load(path, e)
stopifnot(identical(e$score, sorted()))
frame <- structure(list(score=sorted()), class="data.frame", row.names=c(NA_integer_, -2L))
path <- file.path(out, "sorted-frame.rds")
saveRDS(frame, path, version=3, compress=FALSE)
stopifnot(identical(readRDS(path), frame))

named <- structure(c(1L, 2L), names=c("ok", NA_character_))
rows_int <- structure(list(v=c(1L, 2L)), names="v", class="data.frame", row.names=c(9L, 11L))
single_axis <- matrix(1L, 1, 1, dimnames=list(NULL, NA_character_))
path <- file.path(out, "metadata.rda")
save(named, rows_int, single_axis, file=path, compress=FALSE, version=3)
load(path, e)
stopifnot(identical(e$named, named), identical(e$rows_int, rows_int), identical(e$single_axis, single_axis))

# R preserves element names on these metadata vectors when assigned with structure().
# Keep the extent-vector names distinct from names on the dimnames list.
cases <- new.env(parent=emptyenv())
for (form in c("plain", "named")) {
    carrier <- function(x) {
        if (form == "named") names(x) <- paste0("field", seq_along(x))
        x
    }
    add <- function(key, x) assign(paste(key, form, sep="_"), x, envir=cases)
    sizes <- carrier(c(1L, 2L))
    axes <- structure(list(carrier("r"), carrier(c("x", "y"))), names=carrier(c("rows", "cols")))
    add("matrix", array(c(12, 15), dim=sizes, dimnames=axes))
    add("extent", array(c("one","two"), dim=sizes))
    add("logical", array(c(FALSE, TRUE), dim=sizes))
    add("empty_grid", array(integer(), dim=carrier(c(0L, 3L))))
    add("vector", structure(c(4L, 6L), names=carrier(c("left", "right"))))
    add("factor", structure(c(2L, 1L), class=carrier(c("ordered", "factor")), levels=carrier(c("A", "B"))))
    add("date", structure(4L, class=carrier("Date")))
    add("instant", structure(0.5, class=carrier(c("POSIXct", "POSIXt")), tzone=carrier("UTC")))
    for (kind in c("string","integer")) {
        labels <- if (kind == "string") c("A","B") else c(9L,11L)
        add(paste0("rows_",kind), structure(list(c(1L,2L)), names=carrier("v"),
            row.names=carrier(labels), class=carrier("data.frame")))
    }
}
for (form in c("plain", "named")) {
    get_case <- function(key) cases[[paste(key,form,sep="_")]]
    m <- get_case("matrix")
    carriers <- list(dim(m), names(dimnames(m)), dimnames(m)[[1]], dimnames(m)[[2]],
        names(get_case("vector")), levels(get_case("factor")), class(get_case("date")),
        class(get_case("instant")), attr(get_case("instant"),"tzone"), names(get_case("rows_string")),
        attr(get_case("rows_string"),"row.names"), attr(get_case("rows_integer"),"row.names"))
    for (x in carriers) {
        expected <- if (form == "named") paste0("field",seq_along(x)) else NULL
        stopifnot(identical(names(x),expected))
    }
    stopifnot(identical(unname(names(dimnames(m))), c("rows","cols")))
}
row_forms <- list(zero_int=integer(), zero_str=character(), strings=c("A","B"), ints=c(9L,11L),
                  automatic=c(NA_integer_,-2L), explicit=c(NA_integer_,2L))
for (kind in names(row_forms)) for (form in c("absent","empty")) {
    frame <- structure(list(), class="data.frame", row.names=row_forms[[kind]])
    if (form == "empty") names(frame) <- character()
    stopifnot(identical(is.null(names(frame)), form == "absent"),
              identical(.row_names_info(frame,0L), row_forms[[kind]]))
    assign(paste(kind, form, sep="_"), frame, envir=cases)
}
null_column <- structure(list(x=NULL), class="data.frame", row.names=integer())
for (v in 2:3) {
    fixture_path <- function(key, ext) file.path(out, paste0(key, "-v", v, ".", ext))
    path <- fixture_path("carriers", "rda")
    keys <- ls(cases)
    save(list=keys, envir=cases, file=path, version=v, compress=FALSE)
    check <- new.env()
    stopifnot(identical(load(path, check), keys))
    for (key in keys) stopifnot(identical(check[[key]], cases[[key]]))
    for (key in c("matrix_named", "strings_absent", "null_column")) {
        value <- if (key == "null_column") null_column else cases[[key]]
        path <- fixture_path(key, "rds")
        saveRDS(value, path, version=v, compress=FALSE)
        stopifnot(identical(readRDS(path), value))
    }
    path <- fixture_path("null_column", "rda")
    save(null_column, file=path, version=v, compress=FALSE)
    load(path, check)
    stopifnot(identical(check$null_column, null_column))
}
