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
