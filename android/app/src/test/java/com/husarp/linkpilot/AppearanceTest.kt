package com.husarp.linkpilot

import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class AppearanceTest {
    @Test fun followsSystemOnlyInSystemMode() {
        assertTrue(Appearance.System.usesDark(true))
        assertFalse(Appearance.System.usesDark(false))
        assertFalse(Appearance.Light.usesDark(true))
        assertTrue(Appearance.Dark.usesDark(false))
    }
}
