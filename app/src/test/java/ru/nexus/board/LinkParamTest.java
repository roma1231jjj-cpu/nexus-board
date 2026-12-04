package ru.nexus.board;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertTrue;

import org.junit.Test;
import org.junit.runner.RunWith;
import org.robolectric.RobolectricTestRunner;
import org.robolectric.annotation.Config;

import java.lang.reflect.Method;

/**
 * Разбор share-ссылок: имя параметра — только на границе (? & # или начало)
 * и сразу перед '=', иначе 'b' из имени хоста перехватывает параметр.
 */
@RunWith(RobolectricTestRunner.class)
@Config(sdk = 34)
public class LinkParamTest {

    private static String p(String text, String name) throws Exception {
        Method m = MainActivity.class.getDeclaredMethod("linkParam", String.class, String.class);
        m.setAccessible(true);
        return (String) m.invoke(null, text, name);
    }

    @Test
    public void bAndKFromFullLink() throws Exception {
        String link = "https://board.nexus-your-heper.ru/?b=0123456789abcdef&k=abcdef0123456789";
        assertEquals("0123456789abcdef", p(link, "b"));
        assertEquals("abcdef0123456789", p(link, "k"));
    }

    @Test
    public void reversedOrder() throws Exception {
        String link = "https://x.example/?k=kkey-8_ok&b=0123456789abcdef";
        assertEquals("kkey-8_ok", p(link, "k"));
        assertEquals("0123456789abcdef", p(link, "b"));
    }

    @Test
    public void shortBoardWithoutKey() throws Exception {
        assertEquals("abc", p("https://board.example/?b=abc", "b"));
        assertEquals("", p("https://board.example/?b=abc", "k"));
    }

    @Test
    public void fragmentParameter() throws Exception {
        assertEquals("0123456789abcdef", p("https://x.example/#b=0123456789abcdef", "b"));
        assertEquals("0123456789abcdef", p("https://x.example/a#b=0123456789abcdef", "b"));
    }

    @Test
    public void schemelessLink() throws Exception {
        assertEquals("0123456789abcdef", p("board.nexus-your-heper.ru/?b=0123456789abcdef", "b"));
        assertEquals("0123456789abcdef", p("board.nexus-your-heper.ru?b=0123456789abcdef", "b"));
    }

    @Test
    public void keyAcceptsUnicodeLikeServer() {
        assertTrue(Prefs.validKey("ключ-доски-1"));
        assertTrue(Prefs.validKey("abcdef0123456789"));
        assertTrue(Prefs.validKey("клей1234"));
        assertFalse(Prefs.validKey("коротко"));
        assertFalse(Prefs.validKey("с пробелом!"));
        assertFalse(Prefs.validKey(null));
    }

    @Test
    public void bInsideHostOrPathIsIgnored() throws Exception {
        assertEquals("", p("https://my-b.example/board/path", "b"));
        assertEquals("", p("https://my-b.example/board?x=1", "b"));
        assertEquals("", p("https://my-b.example/board", "k"));
        // 'b' в пути перед ?b=: побеждает настоящий параметр
        assertEquals("0123456789abcdef", p("https://my-b.example/board?b=0123456789abcdef", "b"));
    }

    @Test
    public void percentDecoding() throws Exception {
        assertEquals("a b", p("https://x.example/?k=a%20b", "k"));
        assertEquals("a&b", p("https://x.example/?k=a%26b", "k"));
    }

    @Test
    public void caseInsensitiveName() throws Exception {
        assertEquals("0123456789abcdef", p("https://x.example/?B=0123456789abcdef", "b"));
        assertEquals("0123456789abcdef", p("https://x.example/?b=0123456789abcdef", "B"));
    }

    @Test
    public void emptyAndNull() throws Exception {
        assertEquals("", p(null, "b"));
        assertEquals("", p("", "b"));
        assertEquals("", p("https://x.example/?b=", "b"));
    }

    @Test
    public void validKeyMatchesServerRules() {
        // Сервер допускает 8-64 из букв, цифр, _ и -
        org.junit.Assert.assertTrue(Prefs.validKey("0123456789abcdef"));
        org.junit.Assert.assertTrue(Prefs.validKey("0123456789ABCDEF"));
        org.junit.Assert.assertTrue(Prefs.validKey("abcdefgh"));
        org.junit.Assert.assertTrue(Prefs.validKey("key_with-dash_9x"));
        org.junit.Assert.assertTrue(Prefs.validKey("aBcD1234"));
        StringBuilder long64 = new StringBuilder();
        for (int i = 0; i < 64; i++) long64.append('x');
        org.junit.Assert.assertTrue(Prefs.validKey(long64.toString()));
        org.junit.Assert.assertFalse(Prefs.validKey("short7--".substring(0, 7)));
        StringBuilder long65 = new StringBuilder();
        for (int i = 0; i < 65; i++) long65.append('x');
        org.junit.Assert.assertFalse(Prefs.validKey(long65.toString()));
        org.junit.Assert.assertFalse(Prefs.validKey("has space 12"));
        org.junit.Assert.assertFalse(Prefs.validKey(""));
        org.junit.Assert.assertFalse(Prefs.validKey(null));
    }
}
