package com.husarp.linkpilot

import org.junit.Assert.assertEquals
import org.junit.Test

class LogStatisticsTest {
    @Test fun countsOnlyLinksActuallyOpenedOrCopied() {
        fun entry(destination: String, changes: String = "") = LogEntry("", "", destination, "", "", "", changes)

        val statistics = LogStatistics(listOf(
            entry("Firefox"),
            entry("Brave", "skipped Google redirect; removed utm_source"),
            entry("(copied)", "removed ScCid"),
            entry("(copied)"),
            entry("(not opened)", "removed utm_source"),
            entry("(no browser)", "skipped Google redirect"),
        ))

        assertEquals(2, statistics.opened)
        assertEquals(1, statistics.openedClean)
        assertEquals(1, statistics.copiedClean)
        assertEquals(2, statistics.cleaned)
        assertEquals(1, statistics.redirected)
    }
    @Test fun groupsCompletedCleaningByTrackerSiteAndSourceApp() {
        fun entry(destination: String, from: String, url: String, changes: String) = LogEntry("", from, destination, "", url, url, changes)
        val statistics = LogStatistics(listOf(
            entry("Firefox", "chat", "https://www.example.org/one", "skipped Google redirect; removed UTM_Source, utm_source, fbclid"),
            entry("(copied)", "", "https://example.org/two", "removed utm_source"),
            entry("Brave", "chat", "https://other.example/", "skipped Facebook redirect"),
            entry("(not opened)", "chat", "https://ignored.example/", "removed igsh"),
            entry("Brave", "", "https://ignored.example/", ""),
        ))
        assertEquals(listOf("utm_source" to 2, "fbclid" to 1), statistics.trackers)
        assertEquals(listOf("example.org" to 2, "other.example" to 1), statistics.sites)
        assertEquals(listOf("chat" to 2, "" to 1), statistics.sourceApps)
    }
}
